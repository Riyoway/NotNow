import assert from 'node:assert/strict'
import test, { after } from 'node:test'
import path from 'node:path'
import os from 'node:os'
import fs from 'node:fs'
import { spawnSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'

const root = fs.mkdtempSync(path.join(os.tmpdir(),'NotNow desktop '))
after(() => fs.rmSync(root,{recursive:true,force:true,maxRetries:5}))
process.env.NOTNOW_HOME = root
const {desktopRequest: send, inspectDetection} = await import('../src/desktop-bridge.js')
const {buildDesktop} = await import('../src/desktop.js')
const {config} = await import('../src/config.js')
const {activity,policy} = await import('../src/activity.js')
const {run} = await import('../src/cli.js')
const {file,writeJson,loadState} = await import('../src/store.js')
const {gate,intent,context} = await import('../src/queue.js')

test('native panel renders all languages and its controls persist through the bridge',
  {skip:process.platform !== 'win32'}, () => {
    const exe=buildDesktop(['/main:DesktopFixture',fileURLToPath(new URL('./DesktopFixture.cs',import.meta.url))])
    const r=spawnSync(exe,[],{cwd:root,windowsHide:true,timeout:30000,
      env:{...process.env,NOTNOW_NODE:process.execPath,NOTNOW_BRIDGE:fileURLToPath(new URL('../src/desktop-bridge.js',import.meta.url))}})
    const report=file('ui-error.txt')
    assert.equal(r.status,0,fs.existsSync(report) ? fs.readFileSync(report,'utf8') : String(r.error))
    assert.equal(fs.readdirSync(root).filter(name=>name.endsWith('.png')).length,16)
  })

test('GUI edits retain CLI preferences and game choices across select-all and refresh',()=>{
  writeJson(file('config.json'),{cooldownSeconds:17,games:['Manual.exe'],tools:{myTool:'capture'}})
  const a='steam:'+'1'.repeat(32)
  const b='epic:'+'2'.repeat(32)
  send({action:'games',ids:[a,b],value:false})
  run('mode',['game'])
  send({action:'games',ids:[b],value:true})
  assert.deepEqual(config().disabledGames,[a])
  send({action:'uiLanguage',value:'ko'})
  assert.equal(config().uiLanguage,'ko')
  assert.throws(()=>send({action:'uiLanguage',value:'xx'}))
  assert.equal(config().mode,'game')
  assert.equal(config().cooldownSeconds,17)
  assert.equal(config().tools.myTool,'capture')
  send({action:'process',name:'manual.EXE',rule:'exclude'})
  assert.deepEqual(config().games,[])
  assert.deepEqual(config().excludedProcesses,['manual'])
  assert.throws(()=>send({action:'process',name:'C:\\bad\\game.exe',rule:'exclude'}))
  send({action:'process',name:'Manual',rule:'include'})
  assert.deepEqual(config().excludedProcesses,[])
  assert.deepEqual(config().games,['manual'])
  send({action:'process',name:'Manual',rule:'remove'})
  assert.deepEqual(config().games,[])
  send({action:'games',ids:[a,b],value:true})
  assert.deepEqual(config().disabledGames,[])
})

test('exclusions suppress foreground triggers and stale cooldowns while preserving manual protection',()=>{
  const cfg=config({mode:'game-or-fullscreen'})
  const state={enabled:true,until:{game:99999,fullscreen:99999}}
  const raw={excluded:true,shell:3,game:true,fullscreen:true,idleMs:0}
  assert.deepEqual(policy('browser',activity(state,raw,cfg,1),cfg),[])
  state.dnd={reason:'manual'}
  assert.deepEqual(policy('browser',activity(state,raw,cfg,2),cfg),['dnd'])
})

test('detection overlay reads live signals without writing protection history',()=>{
  const state=loadState()
  writeJson(file('config.json'),{mode:'game-pointer'})
  writeJson(file('state.json'),state)
  const before=fs.readFileSync(file('state.json'),'utf8')
  const actual=inspectDetection((cfg,pressure,inventory,options)=>{
    assert.equal(options.foregroundDetails,true)
    return {foregroundApp:'OpenJDK Platform binary',foregroundExe:'java.exe',gameMatch:'manual',
      game:true,fullscreen:false,shell:5,idleMs:2000,pointerInside:true}
  })
  assert.equal(actual.protected,true)
  assert.equal(actual.game,true)
  assert.equal(actual.foregroundApp,'OpenJDK Platform binary')
  assert.equal(actual.foregroundExe,'java.exe')
  assert.equal(actual.gameMatch,'manual')
  assert.equal(actual.pointerInside,true)
  assert.equal(actual.mode,'game-pointer')
  assert.deepEqual(actual.reasons,['game'])
  const moved=inspectDetection(()=>({game:true,fullscreen:false,shell:5,idleMs:2000,pointerInside:false}))
  assert.equal(moved.protected,false)
  writeJson(file('config.json'),{mode:'all'})
  const media=inspectDetection(()=>({foregroundApp:'Chrome',foregroundExe:'chrome.exe',
    gameMatch:'none',game:false,runningGame:false,fullscreen:false,shell:5,idleMs:30000,media:true}))
  assert.equal(media.protected,true)
  assert.equal(media.gameMatch,'none')
  assert.deepEqual(media.reasons,['media'])
  const d3d=inspectDetection(()=>({gameMatch:'none',game:false,runningGame:false,fullscreen:false,shell:3,idleMs:30000}))
  assert.equal(d3d.fullscreen,true)
  assert.equal(d3d.game,false)
  assert.equal(d3d.gameMatch,'none')
  assert.equal(fs.readFileSync(file('state.json'),'utf8'),before)
})

test('recent items omit sensitive context and re-use explicit after-activity approvals',()=>{
  const state=loadState()
  const req=intent(context('codex','a task',root),'browser','Bash',{command:'chrome.exe sensitive'})
  const item=gate(state,req,{enabled:true,reasons:['game']},config({}),Date.now(),true)
  writeJson(file('state.json'),state)
  const history=send({action:'read'}).recent
  assert.equal(history[0].id,item.id)
  assert.ok(!JSON.stringify(history).includes(root))
  assert.ok(!JSON.stringify(history).includes('sensitive'))
  send({action:'hold',id:item.id})
  assert.equal(loadState().items.at(-1).status,'held')
  send({action:'resume',id:item.id})
  assert.equal(loadState().items.at(-1).approval.from,null)
  assert.equal(loadState().items.at(-1).approval.immediate,false)
})
