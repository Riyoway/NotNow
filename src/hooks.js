import { config, defaults } from './config.js'
import { activity } from './activity.js'
import { sample } from './platform.js'
import { loadState, transaction } from './store.js'
import { adapters, denial, normalize } from './adapters.js'
import { reminder, gate } from './queue.js'

export function hook(agent, event, payload, probe = sample) {
  const spec = adapters[agent]
  const pass = spec?.pass || {}
  let cfg, error
  try { cfg = config() } catch (failure) { error = failure; cfg = defaults }
  const { ctx, request, prompt, alternative, quiet } = normalize(agent, event, payload, cfg)
  if (quiet) return pass
  const snapshot = loadState()
  if (!snapshot.enabled) return pass
  if (error) throw error
  const candidates = prompt && snapshot.items.filter(i => i.agent === agent && i.task === ctx.task &&
    i.cwd === ctx.cwd && ['pending','approved'].includes(i.status))
  if (prompt && (!cfg.reminderMinutes || !candidates.length)) return {}
  const pressure = cfg.mode === 'all' && (prompt ? candidates.some(i => i.kind === 'heavy') : request.kind === 'heavy')
  const manual = snapshot.dnd && (!snapshot.dnd.until || snapshot.dnd.until > Date.now())
  if (manual && prompt) return {}
  const raw = manual && !cfg.requireTray ? null : probe(cfg, pressure, false, {hook:true})
  return transaction(state => {
    const now = Date.now()
    // Manual protection already settles the decision. If it just ended, require a fresh sample.
    const status = raw ? activity(state, raw, cfg, now, pressure) :
      { enabled: state.enabled, reasons: [state.dnd && (!state.dnd.until || state.dnd.until > now) ? 'dnd' : 'unknown'] }
    if (prompt) {
      const message = reminder(state, ctx, status, cfg, now)
      return message ? spec.inject(message) : {}
    }
    const result = gate(state, request, status, cfg, now)
    return result.decision === 'defer' ? spec.deny(denial(alternative ? {...result, alternative} : result)) : pass
  })
}

export async function runHook(agent, event) {
  const spec = adapters[agent]
  try {
    let input = ''
    process.stdin.setEncoding('utf8')
    for await (const piece of process.stdin) {
      input += piece
      if (input.length > 4 * 1024 * 1024) throw Error('Too much input.')
    }
    return hook(agent, event, JSON.parse(input))
  } catch {
    // Never echo a raw payload, prompt or exception into the model's context.
    if (event === spec?.prompt) return {}
    if (!spec?.deny) throw Error('Unknown hook adapter.')
    return spec.deny('NotNow could not check or persist this request. Continue file edits or inspect logs. Run notnow doctor and retain the unfinished step in chat.')
  }
}
