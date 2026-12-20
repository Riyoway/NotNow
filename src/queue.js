import fs from 'node:fs'
import path from 'node:path'
import { randomBytes } from 'node:crypto'
import { digest } from './store.js'
import { kinds, suggestions } from './config.js'
import { policy } from './activity.js'
import { describe } from './classify.js'

export const closed = item => ['done', 'skipped', 'cancelled'].includes(item.status)
export function findItem(state, id) {
  const item = state.items.find(i => i.id === id)
  if (!item) throw Error('Unknown operation ID. Run pending --all.')
  return item
}

function canonical(value) {
  if (Array.isArray(value)) return value.map(canonical)
  if (value && typeof value === 'object')
    return Object.fromEntries(Object.keys(value).sort().map(k => [k, canonical(value[k])]))
  return value
}

export function context(agent, task, cwd, manual = false) {
  return { agent, task: manual ? task : digest(String(task || 'unspecified')).slice(0, 20), cwd: path.resolve(cwd) }
}

function workspace(cwd) {
  try {
    const stat = fs.statSync(cwd, { bigint: true })
    if (!stat.isDirectory()) return null
    return digest([fs.realpathSync(cwd), stat.dev, stat.ino, stat.birthtimeNs].join('|'))
  } catch { return null }
}

export function intent(ctx, kind, tool, args, label, deps = []) {
  if (!kinds.includes(kind)) throw Error('Unknown operation type.')
  const key = digest(JSON.stringify(canonical({ ctx, kind, tool, args, label, deps })))
  return { ...ctx, kind, key, intent: label || describe(kind, tool, args),
    source: label ? 'manual' : 'hook', dependencies: deps }
}

function dependenciesReady(state, item) {
  return item.dependencies.every(id => state.items.some(i => i.id === id && i.status === 'done'))
}

export function expire(state, now, status, cfg, eligible = () => true) {
  for (const item of state.items) {
    if (item.status !== 'approved') continue
    if (item.approval.expires <= now) {
      item.status = 'pending'
      item.approval = null
      item.requiresApproval = true
    } else if (item.approval.from === null && status?.enabled && eligible(item) &&
               !policy(item.kind, status, cfg).length) {
      // Start the short retry window only after an observed clearance.
      item.approval.from = now
      item.approval.expires = now + cfg.approvalMinutes * 60000
    }
  }
}

function enqueue(state, request, reasons, now) {
  for (const id of request.dependencies) findItem(state, id)
  const item = {
    ...request, id: randomBytes(6).toString('hex'), createdAt: now,
    workspace: workspace(request.cwd), reasons, manualReason: state.dnd?.reason, status: 'pending',
    requiresApproval: true, approval: null, lastReminder: null
  }
  state.items.push(item)
  return item
}

// An approval releases only a newly requested matching operation. No payload is stored or replayed.
function release(state, item, status, cfg, now) {
  if (!dependenciesReady(state, item)) return 'dependency incomplete'
  if (item.status !== 'approved') return item.status
  if (item.approval.from === null) return 'waiting for clearance'
  if (now < item.approval.from) return 'scheduled'
  if (!item.workspace || workspace(item.cwd) !== item.workspace) return 'workspace changed'
  const reasons = policy(item.kind, status, cfg)
  if (reasons.length && !item.approval.immediate) return 'waiting for clearance'
  item.status = 'issued'
  item.issuedAt = now
  item.approval = null
  item.requiresApproval = true
  return null
}

export function gate(state, request, status, cfg, now, force = false) {
  if ((!state.enabled || !status.enabled) && !force) return { decision: 'allow' }
  expire(state, now, status, cfg, i => i.key === request.key)
  const reasons = policy(request.kind, status, cfg)
  let item = state.items.findLast(i => i.key === request.key && i.status !== 'done')
  if (!item && !reasons.length && !force) return { decision: 'allow' }
  if (!item) item = enqueue(state, request, reasons.length ? reasons : ['manual'], now)
  const why = force ? item.status : release(state, item, status, cfg, now)
  if (!why) return { decision: 'allow', id: item.id, status: item.status }
  return { decision: 'defer', id: item.id, status: item.status, why, kind: item.kind,
    reasons: reasons.length ? reasons : item.reasons, alternative: suggestions[item.kind] }
}

export function decide(state, id, action, options, cfg, now) {
  expire(state, now)
  const item = findItem(state, id)
  if (closed(item)) throw Error('Operation is closed.')
  if (action === 'resume') {
    if (item.status === 'issued') throw Error('Already issued. Mark done, cancel, or hold before another review.')
    if (!item.workspace || workspace(item.cwd) !== item.workspace) throw Error('Workspace changed or unavailable. Review and defer a new intent.')
    if (!dependenciesReady(state, item)) throw Error('Finish dependencies before approval.')
    const from = now + (options.delay || 0)
    const duration = Math.min(cfg.approvalMinutes * 60000, options.immediate ? 60000 : Infinity)
    item.approval = options.after ?
      { from: null, expires: now + cfg.afterMaxHours * 3600000, immediate: false } :
      { from, expires: from + duration, immediate: !!options.immediate }
    item.status = 'approved'
    item.requiresApproval = false
  } else {
    if (action === 'done' && item.status !== 'issued') throw Error('Only issued operations can be marked done.')
    const next = { hold: 'held', skip: 'skipped', cancel: 'cancelled', done: 'done', remind: 'pending' }
    if (!Object.hasOwn(next, action)) throw Error('Invalid decision.')
    item.status = next[action]
    item.approval = null
    item.requiresApproval = !closed(item)
    item.lastReminder = null
  }
  return summary(item)
}

export function claim(state, id, ctx, status, cfg, now) {
  expire(state, now, status, cfg)
  const item = findItem(state, id)
  if (item.source !== 'manual' || item.cwd !== ctx.cwd || item.agent !== ctx.agent || item.task !== ctx.task)
    throw Error('Claim requires the original manual agent, task and working directory.')
  const why = release(state, item, status, cfg, now)
  return { decision: why ? 'defer' : 'allow', why, id, status: item.status }
}

export function reminder(state, ctx, status, cfg, now) {
  const inScope = i => i.agent === ctx.agent && i.task === ctx.task && i.cwd === ctx.cwd
  expire(state, now, status, cfg, inScope)
  if (!state.enabled || !status.enabled || !cfg.reminderMinutes || status.reasons.some(r => r !== 'recent')) return null
  const matching = state.items.filter(inScope)
  if (matching.some(i => i.lastReminder != null && now - i.lastReminder < cfg.reminderMinutes * 60000)) return null
  const eligible = matching.filter(i => ['pending','approved'].includes(i.status) &&
    (!i.approval || (i.approval.from !== null && i.approval.from <= now)) && dependenciesReady(state, i) && i.workspace && workspace(i.cwd) === i.workspace)
  if (!eligible.length) return null
  const items = eligible.slice(0, 3)
  for (const item of items) item.lastReminder = now
  // No user-provided labels, paths, commands or prompts enter developer context.
  return 'NotNow has deferred work for this task (' + items.map(i => i.id + ' ' + i.kind + ' ' + i.status).join(', ') +
    '). Review pending in the conversation. Ask once about pending items: resume now, later, after activity, hold, skip or cancel. ' +
    'For approvals, recheck task, dependencies and host permission before a fresh request. Never replay a command.'
}

export function summary({ key, workspace: identity, ...item }) {
  return item
}
