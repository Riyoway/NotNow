import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { createHash, randomUUID } from 'node:crypto'

if (process.env.NOTNOW_HOME && !path.isAbsolute(process.env.NOTNOW_HOME))
  throw Error('NOTNOW_HOME must be an absolute, trusted directory.')
export const home = path.resolve(process.env.NOTNOW_HOME || path.join(os.homedir(), '.notnow'))
export const digest = value => createHash('sha256').update(value).digest('hex')
export const file = name => path.join(home, name)
export const ensure = dir => fs.mkdirSync(dir, { recursive: true, mode: 0o700 })

export function readJson(target, fallback) {
  try {
    return JSON.parse(fs.readFileSync(target, 'utf8').replace(/^\uFEFF/, ''))
  } catch (error) {
    if (error.code === 'ENOENT' && fallback !== undefined) return fallback
    throw Error('Cannot read valid JSON from ' + target)
  }
}

export function atomic(target, content) {
  ensure(path.dirname(target))
  const tmp = target + '.' + randomUUID() + '.tmp'
  try {
    fs.writeFileSync(tmp, content, { flag: 'wx', mode: 0o600, flush: true })
    fs.renameSync(tmp, target)
  } finally {
    fs.rmSync(tmp, { force: true })
  }
}

export function writeJson(target, data) {
  atomic(target, JSON.stringify(data, null, 2) + '\n')
}

// The same mkdir operation arbitrates Windows and WSL writers on a local drive.
// Never break another writer's lock using an age or a PID from another OS.
export function locked(name, operation) {
  ensure(home)
  const lock = file(name + '.lock')
  const end = Date.now() + 3500
  const pause = new Int32Array(new SharedArrayBuffer(4))
  for (;;) {
    try {
      fs.mkdirSync(lock, { mode: 0o700 })
      break
    } catch (error) {
      if (error.code !== 'EEXIST') throw error
      if (Date.now() > end) throw Error('State is busy. Check ' + lock + ' with doctor.')
      Atomics.wait(pause, 0, 0, 15 + Math.random() * 20)
    }
  }
  try { return operation() } finally { fs.rmdirSync(lock) }
}

export function loadState() {
  const state = readJson(file('state.json'), {
    version: 1, enabled: true, dnd: null, until: {}, items: []
  })
  if (state?.version !== 1 || !Array.isArray(state.items) ||
      typeof state.enabled !== 'boolean' || !state.until || typeof state.until !== 'object') {
    throw Error('Invalid state.json. Restore a valid version before continuing.')
  }
  return state
}

export function transaction(operation) {
  return locked('state', () => {
    const state = loadState()
    const before = JSON.stringify(state)
    const result = operation(state)
    if (before !== JSON.stringify(state)) writeJson(file('state.json'), state)
    return result
  })
}
