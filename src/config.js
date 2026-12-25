import { readJson, file, digest } from './store.js'

export const manualGameId = name => 'manual:' + digest(name).slice(0,32)

export const suggestions = {
  safe: 'Continue background work.',
  headless: 'Keep the browser isolated and headless.',
  browser: 'Use an isolated headless browser or an HTTP check.',
  input: 'Use an application API or isolated automation.',
  focus: 'Read logs or inspect files without activating a window.',
  gui: 'Use a CLI or background debugger.',
  notification: 'Report in the conversation when appropriate.',
  capture: 'Use logs, a DOM snapshot or an isolated page screenshot.',
  heavy: 'Inspect the build log, lint changed files or test one file with a single worker.'
}
export const kinds = Object.keys(suggestions)
export const defaults = {
  mode: 'all', autoGames: true,
  startWithWindows: true, desktopShortcut: true, openAfterInstall: true, requireTray: false,
  uiLanguage: 'auto', disabledGames: [], excludedProcesses: [],
  recentSeconds: 15, idleSeconds: 120, cooldownSeconds: 30,
  cpuThreshold: 85, gpuThreshold: 85, releaseMargin: 10,
  reminderMinutes: 60, approvalMinutes: 30, afterMaxHours: 24,
  gameExecutables: [], managedTools: [], games: [], meetingApps: [], broadcastApps: ['obs64', 'obs32', 'streamlabs desktop'],
  ignoreSignals: [], unknown: 'protect', policy: {}, tools: {}
}
export const signals = ['game', 'runningGame', 'fullscreen', 'broadcast', 'meeting', 'microphone', 'media',
  'presentation', 'busy', 'recent', 'cpu', 'gpu']
const record = x => x !== null && typeof x === 'object' && !Array.isArray(x)
function requireValid(test, key) {
  if (!test) throw Error('Invalid config option ' + key)
}

export function config(input = readJson(file('config.json'), {})) {
  requireValid(record(input), 'root')
  for (const key of Object.keys(input)) requireValid(Object.hasOwn(defaults, key), key)
  const settings = { ...defaults, ...input }
  requireValid(['all','game','game-running','fullscreen','game-or-fullscreen','game-pointer'].includes(settings.mode), 'mode')
  requireValid(typeof settings.autoGames === 'boolean', 'autoGames')
  for (const name of ['startWithWindows','desktopShortcut','openAfterInstall','requireTray'])
    requireValid(typeof settings[name] === 'boolean', name)
  requireValid(['auto','en','ja','ko','zh-CN'].includes(settings.uiLanguage), 'uiLanguage')
  for (const [key, value] of Object.entries(defaults)) {
    const current = settings[key]
    if (typeof value === 'number') {
      const percent = ['cpuThreshold', 'gpuThreshold', 'releaseMargin'].includes(key)
      requireValid(Number.isInteger(current) && current >= 0 && current <= (percent ? 100 : 86400), key)
    } else if (Array.isArray(value)) {
      requireValid(Array.isArray(current) && current.every(s => typeof s === 'string' && s.length > 0 &&
        s.length <= 200 && (key !== 'ignoreSignals' || signals.includes(s))), key)
      if (key === 'gameExecutables' || key === 'managedTools') {
        requireValid(current.every(p => /^[a-z]:\\[^:*?"<>|/]+\.exe$/i.test(p) && !p.split('\\').includes('..')),key)
      } else if (key === 'disabledGames') {
        requireValid(current.every(id => /^(steam|epic|manual):[a-f0-9]{32}$/.test(id)), key)
      } else if (key !== 'ignoreSignals') settings[key] = current.map(s => s.toLowerCase().replace(/\.exe$/, ''))
    }
  }
  requireValid(settings.approvalMinutes > 0, 'approvalMinutes')
  requireValid(settings.afterMaxHours > 0 && settings.afterMaxHours <= 168, 'afterMaxHours')
  requireValid(settings.idleSeconds >= settings.recentSeconds, 'idleSeconds')
  requireValid(settings.releaseMargin < Math.min(settings.cpuThreshold, settings.gpuThreshold), 'releaseMargin')
  requireValid(['protect', 'allow'].includes(settings.unknown), 'unknown')
  requireValid(record(settings.policy) && Object.entries(settings.policy).every(([k,v]) =>
    kinds.includes(k) && ['allow','protect','always'].includes(v)), 'policy')
  requireValid(record(settings.tools) && Object.values(settings.tools).every(k => kinds.includes(k)), 'tools')
  return settings
}
