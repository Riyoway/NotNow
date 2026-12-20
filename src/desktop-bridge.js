// The GUI sends typed edits through stdin. Re-read under the CLI's locks on every write.
import { config } from './config.js'
import { file, readJson, transaction, locked, writeJson } from './store.js'
import { expire, decide } from './queue.js'
import { realpathSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { spawnSync } from 'node:child_process'
import { appInfo, updateApp, downloadSkill, UpdateError } from './updates.js'

function changeProcess(settings, name, rule) {
  if (typeof name !== 'string' || !['include','exclude','remove'].includes(rule))
    throw Error('process')
  const key = name.trim().toLowerCase().replace(/\.exe$/, '')
  if (!key || key.length > 195 || key.endsWith('.') || /[\\/:*?"<>|\x00-\x1f]/.test(key))
    throw Error('process')
  for (const [field, value] of [['games','include'], ['excludedProcesses','exclude']]) {
    const set = new Set(settings[field])
    set.delete(key)
    if (rule === value) set.add(key)
    settings[field] = [...set]
  }
}

function changeConfig(request) {
  return locked('config', () => {
    const target = file('config.json')
    const raw = readJson(target, {})
    const cfg = config(raw)
    switch (request.action) {
      case 'read': return cfg
      case 'mode': case 'uiLanguage': case 'autoGames':
        raw[request.action] = request.value
        break
      case 'process':
        changeProcess(cfg, request.name, request.rule)
        raw.games = cfg.games
        raw.excludedProcesses = cfg.excludedProcesses
        break
      case 'games': {
        if (!Array.isArray(request.ids) || typeof request.value !== 'boolean') throw Error('games')
        const disabled = new Set(cfg.disabledGames)
        for (const id of request.ids) {
          if (request.value) disabled.delete(id)
          else disabled.add(id)
        }
        raw.disabledGames = [...disabled]
        break
      }
      default: throw Error('action')
    }
    const result = config(raw)
    writeJson(target, raw)
    return result
  })
}

export function desktopRequest(request) {
  const stateAction = ['enable','hold','resume'].includes(request.action)
  const cfg = stateAction ? config() : changeConfig(request)
  return transaction(state => {
    const now = Date.now()
    expire(state, now)
    if (request.action === 'enable') {
      if (typeof request.value !== 'boolean') throw Error('enable')
      state.enabled = request.value
    } else if (stateAction) {
      decide(state, request.id, request.action, { after: true }, cfg, now)
    }
    return {
      enabled: state.enabled, mode: cfg.mode, language: cfg.uiLanguage,
      games: cfg.games, excluded: cfg.excludedProcesses, disabled: cfg.disabledGames,
      autoGames: cfg.autoGames,
      recent: state.items.slice(-50).reverse().map(({id,agent,intent,kind,status,reasons,createdAt,source}) =>
        ({id,agent,intent,kind,status,reasons,createdAt,source}))
    }
  })
}

async function updates(action) {
  const {managedSkillCount, updateManagedSkills} = await import('./install.js')
  if (action === 'updates') return {app:appInfo(), skills:managedSkillCount()}
  if (action === 'updateSkill') {
    if (managedSkillCount() === 0) throw new UpdateError('noSkills')
    return updateManagedSkills(await downloadSkill())
  }
  const result = updateApp()
  // Load the new implementation after checkout instead of running stale imports.
  const prepared = spawnSync(process.execPath, ['--input-type=module','-e',
    'import {prepareDesktop} from "./src/desktop.js"; process.stdout.write(prepareDesktop("gui"))'
  ], {cwd:fileURLToPath(new URL('..',import.meta.url)), encoding:'utf8', windowsHide:true, timeout:45000})
  if (prepared.error || prepared.status !== 0) throw new UpdateError('appBuildFailed')
  const old = process.env.NOTNOW_RUNNING_GUI
  const restart = prepared.stdout !== old ? prepared.stdout : undefined
  return { ...result, restart }

}

if (process.argv[1] && realpathSync(process.argv[1]) === fileURLToPath(import.meta.url)) {
  let payload = ''
  process.stdin.setEncoding('utf8')
  for await (const chunk of process.stdin) payload += chunk
  try {
    const request = JSON.parse(payload)
    const result = ['updates','updateApp','updateSkill'].includes(request.action)
      ? await updates(request.action)
      : desktopRequest(request)
    process.stdout.write(JSON.stringify(result))
  } catch (error) {
    const detail = error instanceof UpdateError
      ? error.code
      : error.message === 'process' ? 'invalid' : 'failed'
    process.stdout.write(JSON.stringify({ error: detail }))
  }
}
