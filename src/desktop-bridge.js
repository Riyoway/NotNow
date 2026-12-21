// The GUI sends typed edits through stdin. Re-read under the CLI's locks on every write.
import { config, manualGameId } from './config.js'
import { file, loadState, readJson, transaction, locked, writeJson } from './store.js'
import { expire, decide } from './queue.js'
import { realpathSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { spawnSync } from 'node:child_process'
import { checkAppUpdate, updateApp, downloadSkill, UpdateError } from './updates.js'
import { desktopPath } from './desktop.js'
import { desktopSettings } from './desktop-shell.js'
import { sample } from './platform.js'
import { activity } from './activity.js'
import { install, inventory } from './install.js'
import path from 'node:path'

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
  settings.disabledGames=settings.disabledGames.filter(id=>id!==manualGameId(key))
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
        raw.disabledGames=cfg.disabledGames
        break
      case 'games': {
        if (!Array.isArray(request.ids) || typeof request.value !== 'boolean') throw Error('games')
        const disabled = new Set(cfg.disabledGames)
        const manual = new Set(cfg.games.map(manualGameId))
        for (const id of request.ids) {
          if (typeof id!=='string' || (id.startsWith('manual:') && !manual.has(id))) throw Error('games')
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
  if (request.action === 'inspect') return inspectDetection()
  if (request.action === 'desktopSettings' || request.action === 'desktopPreference') return desktopSettings(request)
  if (request.action === 'agents' || request.action === 'installAgents') {
    try {
      if (request.action === 'installAgents') {
        if (!Array.isArray(request.agents) || !request.agents.length ||
            request.agents.some(agent=>typeof agent !== 'string')) throw Error('Choose at least one supported agent.')
        install(request.agents)
      }
      return { agents:inventory({includeUniversal:true}) }
    } catch (error) {
      return { error:'agentSetupFailed', detail:error.message }
    }
  }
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
      manualGames: cfg.games.map(name=>({ name, id: manualGameId(name) })),
      autoGames: cfg.autoGames,
      recent: state.items.slice(-50).reverse().map(({id,agent,intent,kind,status,reasons,createdAt,source}) =>
        ({id,agent,intent,kind,status,reasons,createdAt,source}))
    }
  })
}

export function inspectDetection(probe = sample, cfg = config(), snapshot = loadState()) {
  const raw = probe(cfg,false,false,{foregroundDetails:true})
  const status = activity(snapshot,raw,cfg,Date.now())
  const fullscreenGame = raw.shell === 3 && !raw.excluded
  return {
    ...status, language:cfg.uiLanguage,
    foregroundApp:raw.foregroundApp ?? null,
    foregroundExe:raw.foregroundExe ?? null,
    gameMatch:raw.gameMatch ?? 'unknown',
    game:raw.game ?? null,
    runningGame:raw.runningGame ?? null,
    runningGameExe:raw.runningGameExe ?? null,
    fullscreen:fullscreenGame ? true : raw.fullscreen ?? null,
    fullscreenGame,
    excluded:raw.excluded ?? false
  }
}

function sameDesktop(a, b) {
  return path.resolve(a).toLowerCase() === path.resolve(b).toLowerCase()
}

function needsDesktopRestart() {
  const running = process.env.NOTNOW_RUNNING_GUI
  return Boolean(running && /^NotNow-[a-f0-9]{12}\.exe$/i.test(path.basename(running)) &&
    !sameDesktop(running,desktopPath()))
}

async function updates(action) {
  const {managedSkillCount, checkManagedSkills, updateManagedSkills} = await import('./install.js')
  if (action === 'updates') {
    const skills = managedSkillCount()
    const check = skills ? downloadSkill().then(checkManagedSkills).catch(error=>({
      detail:error.code || 'failed'
    })) : Promise.resolve(null)
    const app = checkAppUpdate()
    if (app.state === 'current' && needsDesktopRestart()) app.state = 'apply'
    return {app, skills, skillCheck:await check}
  }
  if (action === 'updateSkill') {
    if (managedSkillCount() === 0) throw new UpdateError('noSkills')
    const result = updateManagedSkills(await downloadSkill())
    return { ...result, currentSkills:result.current }
  }
  const result = updateApp()
  if (!result.changed && !needsDesktopRestart()) return result
  // Load the new implementation after checkout instead of running stale imports.
  const prepared = spawnSync(process.execPath, ['--input-type=module','-e',
    'import {prepareDesktop} from "./src/desktop.js"; process.stdout.write(prepareDesktop("gui"))'
  ], {cwd:fileURLToPath(new URL('..',import.meta.url)), encoding:'utf8', windowsHide:true, timeout:45000})
  if (prepared.error || prepared.status !== 0) throw new UpdateError('appBuildFailed')
  const old = process.env.NOTNOW_RUNNING_GUI
  const restart = !old || !sameDesktop(prepared.stdout,old) ? prepared.stdout : undefined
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
      : ['windowsShortcutsFailed','windowsShortcutConflict'].includes(error.message) ? error.message
      : error.message === 'process' ? 'invalid' : 'failed'
    process.stdout.write(JSON.stringify({ error: detail }))
  }
}
