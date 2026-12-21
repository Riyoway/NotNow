import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { spawnSync } from 'node:child_process'
import { config } from './config.js'
import { file, home, locked, readJson, writeJson } from './store.js'
import { desktop, prepareDesktop } from './desktop.js'

const settingsFile = () => file('config.json')
const prefs = ['startWithWindows','desktopShortcut','openAfterInstall','requireTray']

function shortcuts(options = {}) {
  if (process.platform !== 'win32') throw Error('Windows shortcuts are available on Windows only.')
  const script = fs.readFileSync(fileURLToPath(new URL('./windows-links.ps1',import.meta.url)),'utf8')
  const executable = path.join(process.env.SystemRoot,'System32','WindowsPowerShell','v1.0','powershell.exe')
  const linkOptions = {home, testProfile:process.env.NOTNOW_AGENT_HOME, ...options}
  const child = spawnSync(executable, ['-NoProfile','-NonInteractive','-EncodedCommand',Buffer.from(script,'utf16le').toString('base64')], {
    env:{...process.env, NOTNOW_LINK_OPTIONS:JSON.stringify(linkOptions)},
    encoding:'utf8', windowsHide:true, timeout:12000
  })
  if (child.status !== 0) throw Error('windowsShortcutsFailed')
  try { return JSON.parse(child.stdout) }
  catch { throw Error('windowsShortcutsFailed') }
}

function view(values, links) {
  return {
    startWithWindows:links.startup.present, desktopShortcut:links.desktop.present,
    startupConflict:links.startup.conflict, desktopConflict:links.desktop.conflict,
    openAfterInstall:values.openAfterInstall, requireTray:values.requireTray
  }
}

export function desktopSettings(request) {
  if (request.action === 'desktopSettings') return view(config(),shortcuts())
  const { key, value } = request
  if (!prefs.includes(key) || typeof value !== 'boolean') throw Error('Invalid desktop preference.')
  const link = key==='startWithWindows' ? 'startup' : key==='desktopShortcut' ? 'desktop' : null
  const executable = link && value ? prepareDesktop('gui') : undefined
  return locked('config', () => {
    const before = readJson(settingsFile(),{})
    const after = {...before,[key]:value}
    const settings = config(after)
    const links = shortcuts(link ? {[link]:value, executable} : {})
    if (link && links[link].conflict) throw Error('windowsShortcutConflict')
    writeJson(settingsFile(),after)
    return view(settings,links)
  })
}

export async function finishDesktopInstall({launch=true, agentPicker=false} = {}) {
  const details = { startup:false, shortcut:false, opened:false, warnings:[] }
  try {
    const executable = prepareDesktop('gui')
    const current = config()
    try {
      const links = shortcuts({startup:current.startWithWindows, desktop:current.desktopShortcut, executable})
      details.startup = links.startup.present
      details.shortcut = links.desktop.present
      if (links.startup.conflict || links.desktop.conflict)
        details.warnings.push('An existing shortcut named NotNow was preserved.')
    } catch {
      details.warnings.push('Could not register Windows shortcuts.')
    }
    if (launch && (agentPicker || current.openAfterInstall)) {
      await desktop(agentPicker?'gui-setup':'gui-restart')
      details.opened = true
    }
  } catch {
    if (agentPicker) throw Error('Could not start the NotNow setup window.')
    details.warnings.push('Could not start Windows controls. Open NotNow again from the desktop or tray.')
  }
  return details
}

export async function removeDesktopIntegration() {
  if (process.platform !== 'win32' || !fs.existsSync(file('desktop-launch.json'))) return
  const links = shortcuts({startup:false, desktop:false})
  await desktop('stop')
  return links
}
