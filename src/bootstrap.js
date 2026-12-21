import fs from 'node:fs'
import path from 'node:path'
import { spawnSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import { file, home, locked, readJson } from './store.js'
import { appInfo, gitAt, official } from './updates.js'

function sourceCheckout() {
  const target = file('app')
  let previous = null
  try {
    const record = readJson(file('desktop-launch.json'),null)
    if (record?.bridge && path.isAbsolute(record.bridge) && path.basename(record.bridge) === 'desktop-bridge.js')
      previous = path.dirname(path.dirname(record.bridge))
  } catch {
    // A stale GUI launch record is not a reason to replace an existing checkout.
  }
  const invokedCheckout = fileURLToPath(new URL('..',import.meta.url))
  for (const candidate of [previous,target,invokedCheckout]) {
    if (candidate && appInfo(candidate).supported) return candidate
  }
  if (fs.lstatSync(target,{throwIfNoEntry:false}))
    throw Error('The NotNow app folder already exists and is not an official main checkout. Kept: '+target)

  gitAt(home, ['-c','protocol.allow=never','-c','protocol.https.allow=always','-c','http.followRedirects=false',
    'clone','--branch','main','--single-branch','--no-tags','--',official,target], 60000)
  if (!appInfo(target).supported) throw Error('The NotNow checkout could not be verified.')
  return target
}

function npmScript() {
  const launch = process.env.npm_execpath
  const candidates = [
    launch && path.isAbsolute(launch) && /^(npm|npx)-cli\.js$/i.test(path.basename(launch))
      ? path.join(path.dirname(launch),'npm-cli.js') : null,
    path.join(path.dirname(process.execPath),'node_modules','npm','bin','npm-cli.js')
  ]
  return candidates.find(p=>p && fs.existsSync(p))
}

function runNode(args, directory, timeout) {
  const r = spawnSync(process.execPath,args,{
    cwd:directory, windowsHide:true, encoding:'utf8', timeout, maxBuffer:1024 * 1024
  })
  if (r.error || r.status !== 0) throw Error((r.error?.message || r.stderr || r.stdout || 'Exit code '+r.status).trim())
  return r.stdout.trim()
}

export function bootstrap(args) {
  if (process.platform !== 'win32') throw Error('NotNow requires Windows Node.js for one-command setup.')
  const npm = npmScript()
  if (!npm) throw Error('npm was not found. Use the npx command in the README.')
  return locked('bootstrap', () => {
    let checkout
    try { checkout = sourceCheckout() }
    catch (error) {
      if (error.code === 'gitMissing') throw Error('Git for Windows is required for NotNow setup.')
      if (error.code === 'gitFailed') throw Error('Git could not read or download NotNow. Check your connection and run setup again.')
      throw error
    }
    try {
      // Link the maintained checkout so the CLI, hooks and GUI updater use stable files.
      runNode([npm,'install','--global','--no-install-links','--offline','--no-fund','--no-audit',checkout],checkout,90000)
    } catch (error) {
      throw Error('Could not register the NotNow CLI with npm. '+error.message)
    }
    const output = runNode([path.join(checkout,'bin','notnow.js'),'install',...args,'--json'],checkout,120000)
    return {...JSON.parse(output),checkout}
  })
}
