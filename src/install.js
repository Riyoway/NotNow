import fs from 'node:fs'
import path from 'node:path'
import os from 'node:os'
import { fileURLToPath } from 'node:url'
import { isDeepStrictEqual } from 'node:util'
import { adapters } from './adapters.js'
import { atomic, digest, ensure, file, home, locked, readJson, writeJson } from './store.js'
import { assertWindowsInstall, platform, probeStatus, setup } from './platform.js'

const profile = path.resolve(process.env.NOTNOW_AGENT_HOME || os.homedir())
const ledger = file('integrations-' + digest(platform + profile).slice(0, 12) + '.json')
const cli = fileURLToPath(new URL('../bin/notnow.js', import.meta.url))
const skill = fileURLToPath(new URL('../skills/notnow/SKILL.md', import.meta.url))
const windows = process.platform === 'win32'

function paths(agent) {
  const spec = adapters[agent]
  const custom = !process.env.NOTNOW_AGENT_HOME && spec.env && process.env[spec.env]
  if (custom && !path.isAbsolute(custom)) throw Error(spec.env + ' must be absolute.')
  const dir = custom || path.join(profile, spec.directory)
  const skills = spec.shared ? path.join(profile, '.agents') : dir
  return { dir, target: spec.settings && path.join(dir, spec.settings),
    skillPath: path.join(skills, 'skills', 'notnow', 'SKILL.md') }
}

function onPath(name) {
  if (process.env.NOTNOW_AGENT_HOME) return false
  return (process.env.PATH || '').split(path.delimiter).filter(path.isAbsolute).some(dir =>
    (windows ? ['.exe', '.cmd', '.ps1'] : ['']).some(ext => fs.existsSync(path.join(dir, name + ext))))
}

export function inventory({includeUniversal=false} = {}) {
  const entries = readJson(ledger, [])
  return Object.entries(adapters).filter(([name]) => includeUniversal || name !== 'universal').map(([agent, spec]) => {
    const { dir, target, skillPath } = paths(agent)
    const entry = entries.find(e => e.path === target)
    let installed = 'absent'
    if (entry) {
      try {
        const data = readJson(target)
        installed = entry.events.every(e => data.hooks[e.name].some(v => isDeepStrictEqual(v, e.group))) ?
          'configured' : 'changed'
      } catch { installed = 'unreadable' }
    }
    return { agent, detected: fs.existsSync(dir) || onPath(agent), skill: fs.existsSync(skillPath),
      hook: spec.event ? installed : 'advisory only' }
  })
}

function command(agent, args) {
  const parts = [process.execPath, ...args]
  if (parts.some(s => /[\r\n\0]/.test(s))) throw Error('Unsafe path for a hook command.')
  const quote = s => "'" + s.replaceAll("'", "'\\''") + "'"
  if (!windows) return parts.map(quote).join(' ')
  if (agent === 'gemini' || agent === 'codex') return '& ' + parts.map(s => "'" + s.replaceAll("'", "''") + "'").join(' ')
  if (parts.some(s => /["%!$\x60^]/.test(s))) throw Error('Unsupported character in a Windows hook path.')
  return parts.map(s => '"' + s.replaceAll('\\', '/') + '"').join(' ')
}

export function registration(agent, event) {
  const args = [cli, 'hook', agent, event, home]
  if (agent === 'copilot') return { type: 'command', exec: process.execPath, args, timeoutSec: 10 }
  if (agent === 'cursor') return { command: command(agent, args) }
  const launch = adapters[agent].exec ? { command: process.execPath, args } : { command: command(agent, args) }
  const handler = { type: 'command', ...launch, timeout: agent === 'gemini' ? 10000 : 10 }
  return { hooks: [handler] }
}

function plain(value) { return value && typeof value === 'object' && !Array.isArray(value) }

function checkFile(target) {
  const stat = fs.lstatSync(target, { throwIfNoEntry: false })
  if (stat && (!stat.isFile() || stat.nlink !== 1)) throw Error('Refusing to replace linked or special file ' + target)
  return !!stat
}

function settingsFile(target) {
  const before = checkFile(target) ? fs.readFileSync(target, 'utf8') : null
  if (before === null) return { before, data: {} }
  let data
  try { data = JSON.parse(before.replace(/^\uFEFF/, '')) }
  catch { throw Error('Expected strict JSON in ' + target + '. File left unchanged.') }
  // Reject settings we cannot round-trip through JSON.stringify without losing values.
  const stack = []
  const tokens = /"(?:\\.|[^"\\])*"|[{}]|-?\d+(?:\.\d+)?(?:[Ee][+-]?\d+)?/g
  for (const match of before.matchAll(tokens)) {
    const token = match[0]
    if (token === '{') stack.push(new Set())
    else if (token === '}') stack.pop()
    else if (token.startsWith('"')) {
      if (!/^\s*:/.test(before.slice(match.index + token.length))) continue
      const key = JSON.parse(token)
      if (stack.at(-1).has(key)) throw Error('Duplicate JSON keys in ' + target)
      stack.at(-1).add(key)
    } else if (!Number.isFinite(Number(token)) || Math.abs(Number(token)) > Number.MAX_SAFE_INTEGER)
      throw Error('Unsafe numeric precision in ' + target)
  }
  return { before, data }
}

function saveSettings(target, before, data) {
  if ((checkFile(target) ? fs.readFileSync(target, 'utf8') : null) !== before)
    throw Error('Settings changed concurrently. Retry the operation.')
  if (data === null) fs.unlinkSync(target)
  else writeJson(target, data)
}

function planHooks(agent, target) {
  const spec = adapters[agent]
  const { before, data } = settingsFile(target)
  if (!plain(data) || ('hooks' in data && !plain(data.hooks)) ||
      (spec.version && 'version' in data && data.version !== spec.version))
    throw Error('Unsupported settings shape in ' + target)
  const entry = { type: 'hooks', agent, path: target, created: before === null,
    createdHooks: !data.hooks, createdVersion: !!spec.version && !('version' in data), events: [] }
  if (spec.version) data.version = spec.version
  data.hooks ??= {}
  for (const name of [spec.event, spec.prompt].filter(Boolean)) {
    const created = !(name in data.hooks)
    if (created) data.hooks[name] = []
    const list = data.hooks[name]
    if (!Array.isArray(list)) throw Error('Expected an array for ' + name + ' in ' + target)
    const group = registration(agent, name)
    if (list.some(value => isDeepStrictEqual(value, group))) continue
    list.push(group)
    entry.events.push({ name, group, created })
  }
  return { entry, apply() { saveSettings(target, before, data) } }
}

export function install(selected) {
  assertWindowsInstall()
  return locked('install', () => {
    const agents = selected || inventory().filter(a => a.detected).map(a => a.agent)
    if (!agents.length && (selected || !windows))
      throw Error('No agents detected. Specify --agents "codex,claude" or --agents universal.')
    const entries = readJson(ledger, [])
    const seen = new Set(entries.map(e => e.path))
    const plans = []
    const skipped = []
    for (const agent of new Set(agents)) {
      if (!Object.hasOwn(adapters, agent)) throw Error('Unknown agent ' + agent)
      const { target, skillPath } = paths(agent)
      if (target && !seen.has(target)) {
        const plan = planHooks(agent, target)
        if (plan.entry.events.length) plans.push(plan)
        seen.add(target)
      }
      if (seen.has(skillPath)) continue
      seen.add(skillPath)
      const dir = path.dirname(skillPath)
      if (fs.lstatSync(dir, { throwIfNoEntry: false })) { skipped.push(skillPath); continue }
      const content = fs.readFileSync(skill)
      plans.push({ entry: { type: 'skill', agent, path: skillPath, hash: digest(content) }, apply() {
        ensure(path.dirname(dir))
        fs.mkdirSync(dir, { mode: 0o700 })
        fs.writeFileSync(skillPath, content, { flag: 'wx', mode: 0o600 })
      } })
    }
    const probe = windows && probeStatus() !== 'ready' ? setup() : probeStatus()
    if (agents.length) writeJson(file(`skill-runtime-${platform}.json`),{ node:process.execPath, cli, home })
    for (const { entry, apply } of plans) {
      entry.createdDirs = []
      for (let dir = path.dirname(entry.path); dir !== path.dirname(dir) && !fs.existsSync(dir); dir = path.dirname(dir))
        entry.createdDirs.push(dir)
      apply()
      entries.push(entry)
      writeJson(ledger, entries)
    }
    return { agents, added: plans.map(p => p.entry.path), preserved: skipped, probe,
      next: agents.length
        ? 'Restart clients. Review and trust hooks in Codex /hooks and in each host as required. Verify with doctor.'
        : 'No supported agents detected. Run notnow install after installing an agent.' }
  })
}

export function managedSkillCount() {
  return readJson(ledger, []).filter(entry => entry.type === 'skill').length
}

function installedSkill(entry) {
  if (!Object.hasOwn(adapters,entry.agent) || entry.path !== paths(entry.agent).skillPath)
    return {state:'preserved'}
  const stat = fs.lstatSync(entry.path, {throwIfNoEntry:false})
  if (!stat) return {state:'missing'}
  if (!stat.isFile() || stat.nlink !== 1) return {state:'preserved'}
  const content = fs.readFileSync(entry.path)
  const hash = digest(content)
  if (hash !== entry.hash && hash !== entry.pendingHash) return {state:'preserved'}
  return {content, hash}
}

const skillText = content => content.toString('utf8').replace(/\r\n/g,'\n')

export function checkManagedSkills(content) {
  const result = {available:0, current:0, preserved:0, missing:0}
  const target = skillText(content)
  for (const entry of readJson(ledger, [])) {
    if (entry.type !== 'skill') continue
    const installed = installedSkill(entry)
    const state = installed.state || (skillText(installed.content) === target ? 'current' : 'available')
    result[state]++
  }
  return result
}

export function updateManagedSkills(content) {
  return locked('install', () => {
    const entries = readJson(ledger, [])
    const hash = digest(content)
    const target = skillText(content)
    const result = {updated:0, current:0, preserved:0, missing:0}
    for (const entry of entries) {
      if (entry.type !== 'skill') continue
      const installed = installedSkill(entry)
      if (installed.state) {
        result[installed.state]++
        continue
      }
      // If the last update was interrupted, recover ownership from the hash of the file that is present.
      const recovered = Boolean(entry.pendingHash)
      entry.hash = installed.hash
      delete entry.pendingHash
      if (skillText(installed.content) === target) {
        result.current++
        if (recovered) writeJson(ledger, entries)
        continue
      }
      entry.pendingHash = hash
      writeJson(ledger, entries)
      if (!checkFile(entry.path) || digest(fs.readFileSync(entry.path)) !== installed.hash) {
        delete entry.pendingHash
        result.preserved++
        writeJson(ledger, entries)
        continue
      }
      atomic(entry.path,content)
      entry.hash = hash
      delete entry.pendingHash
      writeJson(ledger, entries)
      result.updated++
    }
    return result
  })
}

function removeHooks(entry) {
  const { before, data } = settingsFile(entry.path)
  let changed = false
  let conflict = false
  for (const { name, group, created } of entry.events) {
    const list = data.hooks?.[name]
    if (!Array.isArray(list)) { conflict = true; continue }
    const index = list.findIndex(v => isDeepStrictEqual(v, group))
    if (index < 0) { conflict = true; continue }
    list.splice(index, 1)
    changed = true
    if (created && !list.length) delete data.hooks[name]
  }
  if (changed) {
    if (entry.createdHooks && !Object.keys(data.hooks).length) delete data.hooks
    if (entry.createdVersion && data.version === 1 && !data.hooks) delete data.version
    saveSettings(entry.path, before, entry.created && !Object.keys(data).length ? null : data)
  }
  return !conflict
}

export function uninstall() {
  return locked('install', () => {
    const entries = readJson(ledger, [])
    const removed = [], preserved = []
    for (const entry of entries.reverse()) {
      const { target, skillPath } = paths(entry.agent)
      const isSkill = entry.type === 'skill'
      if ((isSkill ? skillPath : target) !== entry.path) throw Error('Agent home changed. Restore the original settings path.')
      if (!checkFile(entry.path)) continue
      if (isSkill) {
        const hash = digest(fs.readFileSync(entry.path))
        if (hash !== entry.hash && hash !== entry.pendingHash) { preserved.push(entry.path); continue }
        fs.unlinkSync(entry.path)
      } else if (!removeHooks(entry)) { preserved.push(entry.path); continue }
      let parent = path.dirname(entry.path)
      for (const dir of entry.createdDirs || []) {
        if (dir !== parent || dir === profile || dir === path.dirname(dir)) break
        try { fs.rmdirSync(dir) } catch { break }
        parent = path.dirname(dir)
      }
      removed.push(entry.path)
    }
    fs.rmSync(ledger, { force: true })
    return { removed, preserved, retained: home,
      message: 'Restart clients. Review any preserved files. The shared activity probe, preferences and pending work are retained.' }
  })
}
