import fs from 'node:fs'
import path from 'node:path'
import { spawn, spawnSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import { randomUUID } from 'node:crypto'
import { home, file, digest, locked, ensure, readJson, writeJson } from './store.js'
import { probeStatus, setup } from './platform.js'

const source = name => fileURLToPath(new URL('../' + name, import.meta.url))
const files = [
  'native/GameCatalog.cs','native/Desktop.cs','native/Panel.cs','native/Artwork.cs',
  'native/Motion.cs','native/ChoiceMenu.cs','native/RunningProcessPicker.cs','native/ProcessImage.cs','native/RunningApp.cs',
  'native/DetectionOverlay.cs','native/GifLogo.cs','native/TrayPresence.cs','native/DesktopShortcut.cs',
  'native/SmoothWheel.cs','native/AgentSetup.cs'
]
const resources = ['native/Theme.xaml','native/Languages.json','assets/notnow.gif','assets/notnow.ico']

export function desktopPath() {
  const version = digest([...files, ...resources, 'src/desktop.js'].map(name => digest(fs.readFileSync(source(name)))).join(''))
  return file('NotNow-' + version.slice(0,12) + '.exe')
}

export function buildDesktop(extra = []) {
  const net = path.join(process.env.SystemRoot,'Microsoft.NET','Framework64','v4.0.30319')
  const refs = ['System.Windows.Forms.dll','System.Drawing.dll','System.Web.Extensions.dll',
    'System.Xaml.dll','WPF/PresentationCore.dll','WPF/PresentationFramework.dll','WPF/WindowsBase.dll']
  const target = desktopPath()
  const receipt = target + '.sha256'
  if (!extra.length && fs.existsSync(target) && fs.existsSync(receipt) &&
      fs.readFileSync(receipt,'utf8') === digest(fs.readFileSync(target))) return target
  ensure(home)
  const tmp = file('build-' + randomUUID() + '.exe')
  try {
    const r = spawnSync(path.join(net,'csc.exe'), [
      '/nologo','/optimize+','/target:winexe','/platform:x64','/codepage:65001','/out:' + tmp,
      '/win32icon:' + source('assets/notnow.ico'),
      ...refs.map(name => '/r:' + path.join(net,name)),
      ...resources.map(name => '/resource:' + source(name) + ',' + path.basename(name)),
      ...files.map(source), ...extra
    ], {cwd:home,windowsHide:true,encoding:'utf8',timeout:30000})
    if (r.status !== 0) throw Error('Desktop build failed. ' + (r.error?.message || r.stdout || r.stderr))
    if (extra.length) {
      const fixture = file('test-ui.exe')
      fs.renameSync(tmp, fixture)
      return fixture
    }
    fs.renameSync(tmp, target)
    fs.writeFileSync(receipt,digest(fs.readFileSync(target)))
    return target
  } finally {
    fs.rmSync(tmp,{force:true})
  }
}

export function prepareDesktop(action) {
  const trayStart = ['gui','tray','gui-restart','gui-setup'].includes(action)
  const exe = locked('desktop', () => {
    if (!['stop','overlay-stop'].includes(action) && probeStatus() !== 'ready') setup()
    const target = buildDesktop()
    if (trayStart) {
      const record = {executable:target,node:process.execPath,bridge:source('src/desktop-bridge.js')}
      const launch = file('desktop-launch.json')
      if (JSON.stringify(readJson(launch,null)) !== JSON.stringify(record)) writeJson(launch,record)
    }
    return target
  })
  if (trayStart) {
    locked('config', () => {
      const target=file('config.json')
      const settings=readJson(target,{})
      if (!Object.hasOwn(settings,'requireTray')) writeJson(target,{...settings,requireTray:true})
    })
  }
  return exe
}

export async function desktop(action) {
  if (process.platform !== 'win32') throw Error('Start the desktop controls from Windows.')
  const exe = prepareDesktop(action)
  const options = {
    cwd:home, detached:true, windowsHide:true, stdio:'ignore',
    env:{...process.env, NOTNOW_HOME:home, NOTNOW_NODE:process.execPath,
      NOTNOW_BRIDGE:source('src/desktop-bridge.js')}
  }
  if (['stop','overlay-stop'].includes(action)) {
    const result = spawnSync(exe,[action],{...options,detached:false,timeout:17000})
    if (result.error || result.status !== 0) throw Error('Windows controls did not close in time.')
    return { action }
  }
  const child = spawn(exe,[action],options)
  await new Promise((resolve,reject) => {
    child.once('error',reject)
    child.once('spawn',resolve)
  })
  child.unref()
  return { action }
}
