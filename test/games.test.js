import test from 'node:test'
import assert from 'node:assert/strict'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { execFileSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import { activity } from '../src/activity.js'
import { config } from '../src/config.js'

const quiet = { game:false, fullscreen:false, shell:5, idleMs:0, microphone:true, media:true, cpu:98, gpu:98 }
function snapshot(mode, extra={}, state={enabled:true,until:{}}) {
  return activity(state, {...quiet,...extra}, config({mode}), 1000, true)
}

test('game and fullscreen modes isolate their selected signals', () => {
  for(const mode of ['game','fullscreen','game-or-fullscreen','game-pointer']) {
    assert.deepEqual(snapshot(mode,{}).reasons,[])
    assert.deepEqual(snapshot(mode,{}, {enabled:true,until:{},dnd:{reason:'manual'}}).reasons,['dnd'])
  }
  assert.deepEqual(snapshot('game',{fullscreen:true,shell:3}).reasons,[])
  assert.deepEqual(snapshot('game',{game:true}).reasons,['game'])
  assert.deepEqual(snapshot('fullscreen',{game:true}).reasons,[])
  assert.deepEqual(snapshot('fullscreen',{fullscreen:true}).reasons,['fullscreen'])
  assert.deepEqual(snapshot('game-or-fullscreen',{game:true,fullscreen:true}).reasons,['fullscreen','game'])
  assert.throws(()=>config({mode:'games'}))
  assert.throws(()=>config({autoGames:1}))
})

test('pointer mode requires the foreground game and the hit window together', () => {
  const mode='game-pointer'
  assert.deepEqual(snapshot(mode,{pointerInside:true}).reasons,[])
  assert.deepEqual(snapshot(mode,{pointerInside:false,game:true}).reasons,[])
  assert.deepEqual(snapshot(mode,{game:true}).reasons,['unknown'])
  const state={enabled:true,until:{}}
  assert.deepEqual(snapshot(mode,{game:true,pointerInside:true},state).reasons,['game'])
  assert.deepEqual(snapshot(mode,{game:true,pointerInside:false},state).cooling,['game'])
  assert.deepEqual(snapshot('fullscreen',{},state).reasons,[])
})

test('CLI persists mode without replacing other preferences',()=>{
  const dir=fs.mkdtempSync(path.join(os.tmpdir(),'notnow-mode-'))
  try {
    const file=path.join(dir,'config.json')
    fs.writeFileSync(file,'{"games":["sample.exe"]}')
    execFileSync(process.execPath,['bin/notnow.js','mode','game'],{env:{...process.env,NOTNOW_HOME:dir},windowsHide:true})
    assert.deepEqual(JSON.parse(fs.readFileSync(file)),{games:['sample.exe'],mode:'game'})
  } finally {fs.rmSync(dir,{recursive:true,force:true})}
})

test('Windows catalog matches library boundaries, secondary drives and Epic records', {skip:process.platform!=='win32'},()=>{
  const root=fs.mkdtempSync(path.join(os.tmpdir(),'notnow-libraries-'))
  try {
    const write=(rel,text)=>{
      const file=path.join(root,rel)
      fs.mkdirSync(path.dirname(file),{recursive:true})
      fs.writeFileSync(file,text)
    }
    const second=path.join(root,'Second Library')
    write('steamapps/libraryfolders.vdf','"libraryfolders" { "1" { "path" '+JSON.stringify(second)+' } }')
    write('Second Library/steamapps/appmanifest_1.acf','"AppState" { "installdir" "Example" }')
    write('Second Library/steamapps/common/Example/bin/Game.exe','')
    write('Second Library/steamapps/appmanifest_2.acf','"installdir" ".."')
    const manifests='Epic/EpicGamesLauncher/Data/Manifests/'
    write(manifests+'bad.item','{')
    write(manifests+'valid.item',JSON.stringify({InstallLocation:path.join(root,'MyGame'),LaunchExecutable:'Launch.exe'}))
    write('MyGame/Game.exe','')
    write('Other/Game.exe','')
    write('Epic/UnrealEngineLauncher/LauncherInstalled.dat', JSON.stringify({InstallationList:[
      {InstallLocation:path.join(root,'Other')},{InstallLocation:path.join(root,'MyGame')}
    ]}))
    write('Fixture.cs','using System; class Fixture { static void Main(string[] args) { var g=new GameCatalog(); string exe=args.Length==0?null:args[0]; g.Steam(Environment.CurrentDirectory,exe); g.Epic(Environment.CurrentDirectory,exe); Console.Write(g.SteamCount+","+g.EpicCount); } }')
    const opts={windowsHide:true,cwd:root,encoding:'utf8'}
    const compiler=path.join(process.env.SystemRoot,'Microsoft.NET/Framework64/v4.0.30319/csc.exe')
    execFileSync(compiler,['/nologo','/r:System.Web.Extensions.dll','Fixture.cs',fileURLToPath(new URL('../native/GameCatalog.cs',import.meta.url))],opts)
    const check=rel=>execFileSync(path.join(root,'Fixture.exe'),rel?[path.join(root,rel)]:[],opts)
    assert.equal(check(),'1,2')
    assert.equal(check('Second Library/steamapps/common/EXAMPLE/bin/Game.exe'),'1,0')
    assert.equal(check('Second Library/steamapps/common/Example2/app.exe'),'0,0')
    assert.equal(check('MyGame/bin/app.exe'),'0,1')
    assert.equal(check('Other/Game.exe'),'0,1')
    assert.equal(check('MyGame2/Game.exe'),'0,0')
  } finally { fs.rmSync(root,{recursive:true,force:true}) }
})
