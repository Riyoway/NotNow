import { spawnSync } from 'node:child_process'
import fs from 'node:fs'
import path from 'node:path'
import os from 'node:os'
import { fileURLToPath } from 'node:url'
import { randomUUID } from 'node:crypto'
import { digest, ensure, file, home, readJson, writeJson } from './store.js'
import { manualGameId } from './config.js'

const source = fileURLToPath(new URL('../native/Probe.cs', import.meta.url))
const catalog = fileURLToPath(new URL('../native/GameCatalog.cs', import.meta.url))
const processImage = fileURLToPath(new URL('../native/ProcessImage.cs', import.meta.url))
const runningGames = fileURLToPath(new URL('../native/RunningGames.cs', import.meta.url))
const trayPresence = fileURLToPath(new URL('../native/TrayPresence.cs', import.meta.url))
const managed = fileURLToPath(new URL('../native/Managed.cs', import.meta.url))
const sources = [source,catalog,processImage,runningGames,trayPresence,managed]
const sourceHash = () => digest(sources.map(hash).join(''))
const exe = file('probe.exe')
const info = file('probe.json')
const windows = process.platform === 'win32'
const wsl = process.platform === 'linux' && /microsoft/i.test(os.release())
export const platform = windows ? 'windows' : wsl ? 'wsl' : process.platform
const hash = target => digest(fs.readFileSync(target))
const options = { windowsHide: true, shell: false, encoding: 'utf8', maxBuffer: 65536 }

export function probeStatus() {
  if (!windows && !wsl) return 'unsupported'
  if (!fs.existsSync(exe) || !fs.existsSync(info)) return wsl ? 'set a shared NOTNOW_HOME and run setup on Windows' : 'run setup'
  const meta = readJson(info)
  if (meta.source !== sourceHash() || meta.binary !== hash(exe)) return 'probe changed, run setup on Windows'
  return 'ready'
}

export function assertWindowsInstall() {
  if (windows) return
  if (wsl) {
    if (probeStatus() === 'ready') return
    throw Error('NotNow requires the Windows detector in WSL. Run notnow setup on Windows and share its NOTNOW_HOME.')
  }
  throw Error('NotNow supports Windows. Installation is blocked on '+process.platform+'.')
}

export function setup() {
  assertWindowsInstall()
  if (!windows) return probeStatus()
  ensure(home)
  const root = process.env.SystemRoot
  const net = path.join(root, 'Microsoft.NET', 'Framework64', 'v4.0.30319')
  const win = path.join(root, 'System32', 'WinMetadata')
  const tmp = file('probe-' + randomUUID() + '.exe')
  const refs = ['System.Runtime.WindowsRuntime.dll', 'System.Runtime.dll',
    'System.Runtime.InteropServices.WindowsRuntime.dll', 'System.Web.Extensions.dll']
    .map(lib => path.join(net, lib)).concat(['Windows.Media.winmd', 'Windows.Foundation.winmd'].map(lib => path.join(win, lib)))
  try {
    const result = spawnSync(path.join(net, 'csc.exe'), [
      '/nologo', '/optimize+', '/out:' + tmp, ...refs.map(lib => '/r:' + lib), ...sources
    ], { ...options, cwd: home, timeout: 30000 })
    if (result.status !== 0) throw Error('Could not build the Windows probe. ' +
      (result.error?.message || result.stdout || result.stderr))
    fs.renameSync(tmp, exe)
    writeJson(info, { source: sourceHash(), binary: hash(exe) })
    return probeStatus()
  } finally {
    fs.rmSync(tmp, { force: true })
  }
}

export function sample(settings, pressure = false, inventory = false, {foregroundDetails=false, hook=false} = {}) {
  const status = probeStatus()
  if (status !== 'ready') return { unavailable: status }
  const { games, meetingApps, broadcastApps, mode, autoGames, excludedProcesses, disabledGames } = settings
  const disabled = new Set(disabledGames)
  const exclusions = [...excludedProcesses, ...games.filter(name=>disabled.has(manualGameId(name)))]
  const checkRunningGames = (mode === 'all' || mode === 'game-running') &&
    !settings.ignoreSignals.includes('runningGame')
  const r = spawnSync(exe, [], { ...options, cwd: home, timeout: 2500,
    input: JSON.stringify({ games, meetingApps, broadcastApps, pressure, mode, autoGames, inventory, foregroundDetails, checkRunningGames,
      requireTray:settings.requireTray, gameExecutables:settings.gameExecutables,
      skipLoadDuringGame:hook && !settings.ignoreSignals.includes('game') && !settings.ignoreSignals.includes('runningGame'),
      excludedProcesses:exclusions, disabledGames:disabledGames.filter(id=>!id.startsWith('manual:')) }) })
  if (r.status !== 0) return { unavailable: r.error?.code || 'probe failed' }
  try {
    const raw = JSON.parse(r.stdout)
    return raw && typeof raw === 'object' ? raw : { unavailable: 'invalid sample' }
  } catch { return { unavailable: 'invalid sample' } }
}

export function manage(settings,args) {
  if (!windows || probeStatus() !== 'ready') throw Error('Run setup on Windows before managing workers.')
  if (!args.length || !settings.managedTools.some(p => p.toLowerCase() === args[0].toLowerCase()))
    throw Error('Specify a trusted absolute executable path enabled in managedTools.')
  const result = spawnSync(exe,['--manage',...args],{stdio:'inherit',windowsHide:true,shell:false})
  if (result.error) throw result.error
  return result.status ?? 1
}
