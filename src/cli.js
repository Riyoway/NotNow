import fs from 'node:fs'
import { parseArgs } from 'node:util'
import { activity, policy } from './activity.js'
import { config, defaults, kinds, suggestions } from './config.js'
import { file, home, transaction, loadState, readJson, writeJson, locked } from './store.js'
import { claim, closed, context, decide, expire, gate, intent, summary } from './queue.js'
import { platform, probeStatus, setup, sample } from './platform.js'
import { install, inventory, uninstall } from './install.js'

const help = [
  'NotNow  |  Keep working without interrupting the desktop.',
  '',
  '  notnow setup                       Prepare the local activity probe',
  '  notnow bootstrap                   Prepare the checkout and open the GUI agent picker',
  '  notnow gui                         Open Windows controls and show the tray icon',
  '  notnow tray [stop]                 Start or stop the Windows tray icon',
  '  notnow overlay [stop]              Start or stop the Windows detection overlay',
  '  notnow install [--agents LIST]     Auto-detect or specify --agents "codex,claude"',
  '          [--no-launch | --no-desktop]  Skip opening the GUI or all Windows desktop integration',
  '  notnow doctor | status | config    Inspect integrations, activity or settings',
  '  notnow enable | disable            Switch protection on or off',
  '  notnow mode all|game|game-running|fullscreen|game-or-fullscreen|game-pointer',
  '  notnow manage EXE [ARGS...]        Run one opted-in Windows worker from managedTools',
  '  notnow games                       Count Steam and Epic install folders',
  '  notnow dnd on [--for 1h] [--reason meeting] | dnd off',
  '  notnow check KIND                  Get a decision without adding work',
  '  notnow defer KIND --intent TEXT --agent NAME --task LABEL [--depends ID,ID]',
  '  notnow pending [--all]             Include closed records with --all',
  '  notnow resume ID [--after | --in 30m | --now]',
  '  notnow hold ID | remind ID | skip ID | cancel ID | done ID',
  '  notnow claim ID --agent NAME --task LABEL',
  '  notnow uninstall                   Remove managed integrations',
  '',
  'Use --json for structured output or --text for summaries. Pipes default to JSON.',
  'Use --no-color or set NO_COLOR=1 for plain text in a terminal.',
  '',
  'Types include ' + kinds.join(', ') + '.',
  'Resume authorizes one reviewed retry. Only --now overrides active protection.',
  'No command executes deferred work. Durations use s, m, h or d.'
].join('\n')

function parse(args, count, strings = [], switches = []) {
  const options = Object.fromEntries([...strings.map(k => [k, {type: 'string'}]),
    ...switches.map(k => [k, {type: 'boolean'}])])
  const { values, positionals } = parseArgs({ args, allowPositionals: true, options })
  if (positionals.length !== count) throw Error('Unexpected or missing argument. Run notnow help.')
  return [positionals[0], values]
}

function duration(value) {
  const m = /^([1-9]\d{0,6})([smhd])$/.exec(value)
  if (!m) throw Error('Expected a duration such as 30m or 1h.')
  const ms = Number(m[1]) * { s: 1000, m: 60000, h: 3600000, d: 86400000 }[m[2]]
  if (ms > 365 * 86400000) throw Error('Duration exceeds one year.')
  return ms
}

function manual(options) {
  if (![options.agent, options.task].every(v => v && /^[\w.-]{1,80}$/.test(v)))
    throw Error('Supply --agent and --task using short letters, digits, dot, dash or underscore labels.')
  return context(options.agent, options.task, process.cwd(), true)
}

function doctor() {
  const issues = []
  const inspect = operation => {
    try { return operation() } catch (error) { issues.push(error.message); return null }
  }
  for (const name of ['state.lock', 'install.lock'])
    if (fs.existsSync(file(name))) issues.push('Lock present. Only remove an abandoned empty lock directory after all writers exit. ' + file(name))
  const cfg = inspect(() => config())
  const state = inspect(loadState)
  const probe = inspect(probeStatus)
  const agents = inspect(inventory)
  const status = cfg && state && inspect(() => activity(state, sample(cfg, true), cfg, Date.now(), true))
  if (probe !== 'ready' || status?.unavailable) issues.push('Automatic detection unavailable. Review probe status and unknown policy.')
  return { platform, home, probe, status, agents, issues,
    note: 'Configured files do not prove host trust, version compatibility or activation. Verify in the client.' }
}

export function run(command, args) {
  if (['help','--help','-h'].includes(command)) return help
  if (command === 'doctor') return doctor()
  if (['tray','gui','overlay'].includes(command)) {
    const stop = command !== 'gui' && args[0] === 'stop'
    parse(args, stop ? 1 : 0)
    const action = stop ? command === 'overlay' ? 'overlay-stop' : 'stop' : command
    return import('./desktop.js').then(({desktop}) => desktop(action))
  }
  if (command === 'mode') {
    const [mode] = parse(args, 1)
    return locked('config', () => {
      const target = file('config.json')
      const data = readJson(target, {})
      config(data)
      config({ ...data, mode })
      writeJson(target, { ...data, mode })
      return { mode }
    })
  }
  if (command === 'games') {
    parse(args, 0)
    const cfg = config()
    return { autoGames: cfg.autoGames, ...sample(cfg, false, true) }
  }
  if (command === 'setup') {
    parse(args, 0)
    const probe = setup()
    if (!fs.existsSync(file('config.json'))) writeJson(file('config.json'), defaults)
    return { home, probe }
  }
  if (command === 'setup-desktop') {
    parse(args, 0)
    if (platform !== 'windows') throw Error('NotNow requires Windows for desktop setup.')
    return import('./desktop-shell.js').then(async ({finishDesktopInstall}) => ({
      agentPicker:true, desktop:await finishDesktopInstall({agentPicker:true, launch:!process.env.NOTNOW_AGENT_HOME})
    }))
  }
  if (command === 'install' || command === 'bootstrap') {
    const [, options] = parse(args, 0, ['agents'], ['no-launch','no-desktop'])
    // PowerShell can pass an unquoted comma list through npm's .ps1 shim as one space-joined argument.
    const agents = options.agents?.split(/[,\s]+/).filter(Boolean)
    if (agents && !agents.length) throw Error('Specify at least one agent with --agents.')
    if (command === 'bootstrap') return import('./bootstrap.js').then(({bootstrap})=>bootstrap(args))
    const result = install(agents)
    if (platform !== 'windows' || options['no-desktop'] || process.env.NOTNOW_AGENT_HOME ||
        (result.agents.length > 0 && result.agents.every(agent => agent === 'universal'))) return result
    return import('./desktop-shell.js').then(async ({finishDesktopInstall}) => ({
      ...result, desktop:await finishDesktopInstall({launch:!options['no-launch']})
    }))
  }
  if (command === 'uninstall') {
    parse(args, 0)
    const result = uninstall()
    if (platform !== 'windows') return result
    return import('./desktop-shell.js').then(async ({removeDesktopIntegration}) => {
      try { await removeDesktopIntegration() }
      catch { result.warning='Could not fully remove Windows desktop integration.' }
      return result
    })
  }
  if (command === 'config') return { path: file('config.json'), settings: config() }
  if (['enable','disable'].includes(command)) {
    parse(args, 0)
    return transaction(state => ({ enabled: state.enabled = command === 'enable' }))
  }
  if (command === 'dnd') {
    const [mode, options] = parse(args, 1, ['for','reason'])
    const reason = options.reason || 'manual'
    if (!['manual','game','meeting','video','sharing','streaming'].includes(reason) || !['on','off'].includes(mode))
      throw Error('Use dnd on or off. Reasons include manual, game, meeting, video, sharing and streaming.')
    const until = options.for ? Date.now() + duration(options.for) : null
    return transaction(state => ({ enabled: state.enabled, dnd: state.dnd = mode === 'on' ? { reason, until } : null }))
  }
  if (command === 'pending') {
    const [, options] = parse(args, 0, [], ['all'])
    return transaction(state => {
      expire(state, Date.now())
      return state.items.filter(i => options.all || !closed(i)).map(summary)
    })
  }
  const cfg = config()
  if (['resume','hold','remind','skip','cancel','done'].includes(command)) {
    const [id, options] = command === 'resume' ? parse(args, 1, ['in'], ['after','now']) : parse(args, 1)
    if (Object.keys(options).length > 1) throw Error('Choose one resume mode.')
    const timing = { delay: options.in === undefined ? 0 : duration(options.in), immediate: options.now,
      after: !options.now && options.in === undefined }
    return transaction(state => decide(state, id, command, timing, cfg, Date.now()))
  }
  if (!['status','check','defer','claim'].includes(command)) throw Error('Unknown command. Run notnow help.')
  const [arg, options] = command === 'defer' ? parse(args, 1, ['agent','task','intent','depends']) :
    command === 'claim' ? parse(args, 1, ['agent','task']) : parse(args, command === 'status' ? 0 : 1)
  if (['check','defer'].includes(command) && !kinds.includes(arg)) throw Error('Unknown operation type. Run notnow help.')
  if (command === 'check' && (cfg.policy[arg] === 'allow' ||
      (!cfg.policy[arg] && ['safe','headless'].includes(arg)))) return {kind:arg, decision:'allow', reasons:[]}
  const pressure = command === 'status' || (cfg.mode === 'all' && (command === 'claim' || arg === 'heavy'))
  const raw = sample(cfg, pressure)
  return transaction(state => {
    const now = Date.now()
    const status = activity(state, raw, cfg, now, pressure)
    if (command === 'status') {
      expire(state, now, status, cfg)
      return { platform, ...status }
    }
    if (command === 'claim') return claim(state, arg, manual(options), status, cfg, now)
    if (command === 'check') {
      const reasons = policy(arg, status, cfg)
      return { kind: arg, decision: reasons.length ? 'defer' : 'allow', reasons,
        alternative: reasons.length ? suggestions[arg] : undefined }
    }
    if (!options.intent?.trim() || options.intent.length > 200 || /[\x00-\x1f]/.test(options.intent))
      throw Error('Supply a short non-sensitive --intent description.')
    const request = intent(manual(options), arg, '', {}, options.intent, options.depends?.split(','))
    return gate(state, request, status, cfg, now, true)
  })
}
