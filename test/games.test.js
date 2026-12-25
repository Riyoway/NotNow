import test from 'node:test'
import assert from 'node:assert/strict'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { execFileSync, spawn } from 'node:child_process'
import { once } from 'node:events'
import { fileURLToPath } from 'node:url'
import { activity, policy } from '../src/activity.js'
import { config } from '../src/config.js'

const quiet = { game:false, runningGame:false, fullscreen:false, shell:5, idleMs:0, microphone:true, media:true, cpu:98, gpu:98 }
function snapshot(mode, extra={}, state={enabled:true,until:{}}) {
  return activity(state, {...quiet,...extra}, config({mode}), 1000, true)
}

test('game and fullscreen modes isolate their selected signals', () => {
  for(const mode of ['game','game-running','fullscreen','game-or-fullscreen','game-pointer']) {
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

test('a background game protects in all and game-running modes independently of foreground activity',()=>{
  const cfg=config({mode:'game-running'})
  const state={enabled:true,until:{}}
  const away={game:false,runningGame:true,fullscreen:false,excluded:true}
  const live=activity(state,away,cfg,1000)
  assert.deepEqual(policy('browser',live,cfg),['runningGame'])
  assert.deepEqual(policy('safe',live,cfg),[])
  assert.ok(snapshot('all',away).reasons.includes('runningGame'))
  assert.deepEqual(snapshot('game',away).reasons,[])
  assert.deepEqual(snapshot('game-pointer',away).reasons,[])
  assert.deepEqual(snapshot('fullscreen',away).reasons,[])
  assert.deepEqual(activity(state,{...away,runningGame:false},cfg,1500).cooling,['runningGame'])
  assert.equal(activity(state,{...away,runningGame:false},cfg,31001).protected,false)
  assert.deepEqual(snapshot('game-running',{runningGame:null}).reasons,['unknown'])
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
    execFileSync(process.execPath,['bin/notnow.js','mode','game-running'],{env:{...process.env,NOTNOW_HOME:dir},windowsHide:true})
    assert.deepEqual(JSON.parse(fs.readFileSync(file)),{games:['sample.exe'],mode:'game-running'})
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

test('native checks protect for windowless Steam and Epic processes and release after exit',
  {skip:process.platform!=='win32'}, async ()=>{
    const root=fs.mkdtempSync(path.join(os.tmpdir(),'notnow-running-games-'))
    const children=[]
    const native=name=>fileURLToPath(new URL('../native/'+name,import.meta.url))
    const compiler=path.join(process.env.SystemRoot,'Microsoft.NET/Framework64/v4.0.30319/csc.exe')
    const opts={cwd:root,windowsHide:true,encoding:'utf8'}
    function write(relative,body) {
      const target=path.join(root,relative)
      fs.mkdirSync(path.dirname(target),{recursive:true})
      fs.writeFileSync(target,body)
      return target
    }
    async function start(target) {
      const child=spawn(target,[],{cwd:root,windowsHide:true,stdio:'ignore'})
      await once(child,'spawn')
      children.push({child,stop:target+'.stop'})
    }
    try {
      write('Quiet.cs','class Quiet { static void Main() { string stop=System.Reflection.Assembly.GetExecutingAssembly().Location+".stop"; for(int i=0;i<600 && !System.IO.File.Exists(stop);i++) System.Threading.Thread.Sleep(100); } }')
      const steamFolder=path.join(root,'steamapps/common/FixtureSteam')
      const epicFolder=path.join(root,'FixtureEpic')
      write('steamapps/appmanifest_123.acf','"AppState" { "installdir" "FixtureSteam" }')
      write('Epic/EpicGamesLauncher/Data/Manifests/fixture.item',JSON.stringify({
        AppName:'FixtureEpic',InstallLocation:epicFolder,LaunchExecutable:'NotNowFixtureEpic.exe'
      }))
      fs.mkdirSync(steamFolder,{recursive:true})
      fs.mkdirSync(epicFolder,{recursive:true})
      const steamExe=path.join(steamFolder,'NotNowFixtureSteam.exe')
      const epicExe=path.join(epicFolder,'NotNowFixtureEpic.exe')
      execFileSync(compiler,['/nologo','/target:winexe','/out:'+steamExe,'Quiet.cs'],opts)
      fs.copyFileSync(steamExe,epicExe)
      const runner=write('Check.cs',[
        'using System;',
        'using System.Linq;',
        'class Check { static void Main(string[] a) {',
        '  if(a[0]=="helper"){ Console.Write(RunningGames.Helper(a[1])); return; }',
        '  if(a[0]=="geometry"){ Console.Write(RunningGames.CoversMonitor(-1920,-200,0,880,-1920,-200,0,880) && !RunningGames.CoversMonitor(-1880,-190,-40,830,-1920,-200,0,880)); return; }',
        '  if(a[0]=="runtime"){ Console.Write(RunningGames.BundledRuntime(a[1])); return; }',
        '  var group=new GameCatalog();',
        '  if(a[0]=="steam")group.Steam(Environment.CurrentDirectory,null);',
        '  if(a[0]=="epic")group.Epic(Environment.CurrentDirectory,null);',
        '  string[] off=a[1]=="off"?group.Games.Select(g=>g.Id).ToArray():new string[0];',
        '  string[] registered=a[2]=="-"?new string[0]:new[]{a[2]};',
        '  string[] excluded=a[3]=="-"?new string[0]:new[]{a[3]};',
        '  var result=RunningGames.Find(registered,excluded,off,new Lazy<GameCatalog>(()=>group));',
        '  Console.Write(result??"none");',
        '} }'
      ].join('\n'))
      const testExe=path.join(root,'Check.exe')
      execFileSync(compiler,['/nologo','/out:'+testExe,'/r:System.Web.Extensions.dll',runner,
        native('RunningGames.cs'),native('GameCatalog.cs'),native('ProcessImage.cs')],opts)
      function check(source,state,registered='-',excluded='-') {
        return execFileSync(testExe,[source,state,registered,excluded],opts)
      }
      assert.equal(check('geometry','-'),'True')
      for (const name of ['wallpaper64','GameLauncher','EasyAntiCheat_EOS','CrashReportClient'])
        assert.equal(check('helper',name),'True')
      assert.equal(check('helper','AdventureGame'),'False')
      assert.equal(check('runtime','C:\\Users\\user\\.minecraft\\runtime\\java-runtime-gamma\\windows-x64\\java-runtime-gamma\\bin\\javaw.exe'),'True')
      assert.equal(check('runtime','D:\\IDE\\runtime\\java\\windows-x64\\java\\bin\\javaw.exe'),'False')
      const helper=path.join(steamFolder,'UnityCrashHandler64.exe')
      fs.copyFileSync(steamExe,helper)
      await start(helper)
      assert.equal(check('steam','on'),'none')
      await start(steamExe)
      await start(epicExe)
      assert.equal(check('manual','on','NOTNOWFIXTURESTEAM'),'NotNowFixtureSteam')
      assert.equal(check('manual','on','NotNowFixtureSteam','notnowfixturesteam'),'none')
      assert.equal(check('steam','on'),'NotNowFixtureSteam')
      assert.equal(check('steam','off','NotNowFixtureSteam'),'none')
      assert.equal(check('epic','on'),'NotNowFixtureEpic')
      assert.equal(check('epic','on','-','NotNowFixtureEpic'),'none')
      assert.equal(check('epic','off'),'none')

      const env={...process.env,NOTNOW_HOME:path.join(root,'state')}
      const cli=fileURLToPath(new URL('../bin/notnow.js',import.meta.url))
      fs.mkdirSync(env.NOTNOW_HOME)
      fs.writeFileSync(path.join(env.NOTNOW_HOME,'config.json'),JSON.stringify({
        mode:'game-running', autoGames:false, games:['NotNowFixtureSteam.exe'], cooldownSeconds:0
      }))
      execFileSync(process.execPath,[cli,'setup'],{...opts,env})
      const decision=JSON.parse(execFileSync(process.execPath,[cli,'check','browser','--json'],{...opts,env}))
      assert.equal(decision.decision,'defer')
      assert.deepEqual(decision.reasons,['runningGame'])
      const exited=once(children[1].child,'exit')
      fs.writeFileSync(children[1].stop,'')
      await exited
      const clear=JSON.parse(execFileSync(process.execPath,[cli,'check','browser','--json'],{...opts,env}))
      assert.equal(clear.decision,'allow')
    } finally {
      for (const {child,stop} of children) {
        if (child.exitCode==null && child.signalCode==null) {
          const exited=once(child,'exit')
          fs.writeFileSync(stop,'')
          await exited
        }
      }
      fs.rmSync(root,{recursive:true,force:true})
    }
  })
