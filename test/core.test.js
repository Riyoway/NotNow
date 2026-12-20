import test from 'node:test'
import assert from 'node:assert/strict'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { config } from '../src/config.js'
import { activity, policy } from '../src/activity.js'
import { classify } from '../src/classify.js'
import { context, claim, gate, decide, intent, reminder, expire } from '../src/queue.js'

const cfg = config({})
const state = () => ({ enabled:true, dnd:null, until:{}, items:[] })
const raw = { game:false, runningGame:false, fullscreen:false, meeting:false, broadcast:false, shell:5,
  media:false, microphone:false, idleMs:180000, cpu:10, gpu:10 }
const clear = { enabled:true, reasons:[] }
const gaming = { enabled:true, reasons:['game'] }
const ctx = context('codex','my session',process.cwd())
const req = intent(ctx,'browser','Bash',{command:'playwright test --headed'})

test('gaming and borderless fullscreen protect the desktop through a brief Alt+Tab', () => {
  const s = state()
  const seen = activity(s,{...raw,game:true,fullscreen:true},cfg,100)
  assert.deepEqual(policy('gui',seen,cfg), ['fullscreen','game'])
  assert.deepEqual(policy('safe',seen,cfg),[])
  assert.deepEqual(policy('headless',seen,cfg),[])
  assert.deepEqual(activity(s,raw,cfg,3000).cooling.sort(), ['fullscreen','game'])
  assert.equal(activity(s,raw,cfg,30101).protected,false)
  assert.equal(activity(s,{...raw,shell:3},cfg,31000).reasons.includes('game'),true)
})

test('activity categories, idle, foreground absence and timers', () => {
  for (const sample of [{media:true},{broadcast:true},{meeting:true},{microphone:true},
    {fullscreen:true},{shell:4},{idleMs:10}]) {
    const status = activity(state(),{...raw,...sample},cfg,0)
    for (const kind of ['browser','notification','gui','capture','input','focus'])
      assert.ok(policy(kind,status,cfg).length)
  }
  const s = state()
  assert.equal(activity(s,{...raw,backgroundGame:true},cfg,0).protected,false)
  assert.equal(activity(s,raw,cfg,0).idle,true)
  s.dnd = {reason:'sharing',until:50}
  assert.ok(activity(s,raw,cfg,49).protected)
  assert.equal(activity(s,raw,cfg,50).protected,false)
  s.enabled = false
  assert.deepEqual(policy('browser',activity(s,{...raw,game:true},cfg,50),cfg),[])
})

test('CPU/GPU pressure uses a lower release threshold and affects only heavy work', () => {
  for (const key of ['cpu','gpu']) {
    const s = state()
    const check = (value,time) => activity(s,{...raw,[key]:value},cfg,time,true)
    assert.deepEqual(policy('heavy',check(90,0),cfg),[key])
    assert.deepEqual(policy('gui',check(79,29000),cfg),[])
    assert.deepEqual(check(60,45000).cooling,[key])
    assert.deepEqual(check(60,60000).reasons,[])
  }
  assert.deepEqual(policy('heavy',activity(state(),{...raw,idleMs:0},cfg,0),cfg),[])
})

test('missing probes protect disruptive calls, partial loss remains diagnosable', () => {
  const status = activity(state(),{unavailable:'unsupported'},cfg,0)
  assert.deepEqual(policy('gui',status,cfg),['unknown'])
  assert.deepEqual(policy('headless',status,cfg),[])
  assert.equal(status.idle,null)
  const partial = activity(state(),{...raw,media:undefined,gpu:null},cfg,0,true)
  assert.deepEqual(partial.missing,['media','gpu'])
  assert.equal(partial.protected,false)
  assert.equal(activity(state(),{},config({unknown:'allow'}),0).protected,false)
  assert.equal(activity(state(),{...raw,media:true},config({ignoreSignals:['media']}),0).protected,false)
})

test('configuration rejects invalid rules and honors explicit tool classes', () => {
  for (const input of [{typo:true},{cpuThreshold:1},{games:'bad'},{policy:{gui:'if-busy'}},
    {tools:{Custom:'unknown'}},{ignoreSignals:['dnd']},{cooldownSeconds:-1},{approvalMinutes:0}])
    assert.throws(() => config(input))
  const custom = config({games:['Example.EXE'],policy:{gui:'allow',input:'always'},tools:{Custom:'gui'}})
  assert.deepEqual(custom.games,['example'])
  assert.equal(classify('Custom',{},custom),'gui')
  assert.deepEqual(policy('gui',gaming,custom),[])
  assert.deepEqual(policy('input',clear,custom),['policy'])
})

test('shell classifier handles desktop tools and leaves background work available', () => {
  const cases = {
    safe:['git status','npm test','node --test','npm run build','Get-Content main.js','dotnet test'],
    input:['python -c "import pyautogui"','[System.Windows.Forms.SendKeys]::SendWait("x")','xdotool click 1'],
    focus:['wmctrl -a session','SetForegroundWindow(1)'],
    gui:['Start-Process notepad.exe','start calc','code .','windbg.exe -p 123'],
    capture:['screencapture desktop.png','ffmpeg -f gdigrab -i desktop out.mp4'],
    notification:['notify-send hello','New-BurntToastNotification -Text hi'],
    heavy:['cargo build --release','docker build .','cmake --build build --parallel 16'],
    browser:['npx playwright test --headed','npx playwright test --ui','start https://example.org',
      'chrome.exe','chromium --headless && firefox','python -c "webbrowser.open(url)"'],
    headless:['npx playwright test','chromium --headless=new','npx cypress run']
  }
  for (const [kind, commands] of Object.entries(cases))
    for (const command of commands) assert.equal(classify('Bash',{command},cfg),kind,command)
  assert.equal(classify('apply_patch',{command:'chrome.exe --headed'},cfg),'safe')
  assert.equal(classify('mcp__claude-in-chrome__navigate',{},cfg),'browser')
  assert.equal(classify('mcp__cua_repl__js',{},cfg),'input')
  assert.equal(classify('mcp__desktop__screenshot',{},cfg),'capture')
})

test('retry needs approval even after clearance, and cannot change the input or origin', () => {
  const s = state()
  const {id} = gate(s,req,gaming,cfg,0)
  assert.equal(gate(s,req,clear,cfg,50).decision,'defer')
  assert.equal(s.items.length,1)
  decide(s,id,'resume',{immediate:true},cfg,100)
  for (const changed of [{...ctx,agent:'claude'},{...ctx,task:'elsewhere'},ctx]) {
    const fresh = intent(changed,'browser','Bash',{command:changed===ctx?'different':'playwright test --headed'})
    assert.equal(gate(s,fresh,gaming,cfg,110).decision,'defer')
  }
  assert.deepEqual(gate(s,req,gaming,cfg,120),{decision:'allow',id,status:'issued'})
  assert.equal(gate(s,req,gaming,cfg,121).decision,'defer')
  decide(s,id,'done',{},cfg,122)
  assert.equal(gate(s,req,clear,cfg,123).decision,'allow')
  assert.ok(!JSON.stringify(s).includes('--headed'))
})

test('after protection approval survives a 45-minute stream, then expires if unused', () => {
  const s = state()
  const {id} = gate(s,req,gaming,cfg,0)
  decide(s,id,'resume',{after:true},cfg,0)
  const minute = 60000
  assert.equal(gate(s,req,gaming,cfg,44*minute).decision,'defer')
  expire(s,45*minute,clear,cfg)
  assert.equal(s.items[0].approval.from,45*minute)
  assert.equal(gate(s,req,clear,cfg,76*minute).decision,'defer')
  decide(s,id,'resume',{after:true},cfg,76*minute)
  assert.equal(gate(s,req,clear,cfg,77*minute).decision,'allow')
})

test('scheduled, indefinite, expired, skipped and cancelled requests are never silently released', () => {
  for (const [action,status] of [['hold','held'],['skip','skipped'],['cancel','cancelled']]) {
    const s = state()
    const {id} = gate(s,req,gaming,cfg,0)
    decide(s,id,action,{},cfg,10)
    assert.equal(gate(s,req,clear,cfg,500000).status,status)
    assert.equal(reminder(s,ctx,clear,cfg,500000),null)
  }
  const s = state()
  const {id} = gate(s,req,gaming,cfg,0)
  decide(s,id,'resume',{immediate:true},cfg,0)
  assert.equal(gate(s,req,clear,cfg,60001).status,'pending')
  decide(s,id,'resume',{delay:1000},cfg,70000)
  assert.equal(gate(s,req,clear,cfg,70999).why,'scheduled')
  assert.equal(gate(s,req,gaming,cfg,71000).decision,'defer')
  assert.equal(gate(s,req,clear,cfg,72000).decision,'allow')
})

test('reminders are quiet, scoped, rate limited and free of user-supplied labels', () => {
  const s = state()
  const request = intent(ctx,'browser','',{},'untrusted words')
  gate(s,request,gaming,cfg,0,true)
  assert.equal(reminder(s,ctx,gaming,cfg,10),null)
  assert.equal(reminder(s,{...ctx,task:'other'},clear,cfg,20),null)
  assert.equal(reminder(s,ctx,clear,{...cfg,reminderMinutes:0},25),null)
  const msg = reminder(s,ctx,clear,cfg,30)
  assert.ok(msg && !msg.includes('untrusted words'))
  assert.equal(reminder(s,ctx,clear,cfg,31),null)
  assert.ok(reminder(s,ctx,clear,cfg,3600031))
})

test('manual claims check dependencies, task and workspace identity before issue', () => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(),'notnow-context-'))
  try {
    const scope = context('test','demo',dir,true)
    const s = state()
    const add = (name,deps) => gate(s,intent(scope,'gui','',{},name,deps),clear,cfg,0,true).id
    const parent = add('parent')
    const child = add('child',[parent])
    assert.throws(() => decide(s,child,'resume',{},cfg,1),/dependencies/)
    assert.throws(() => decide(s,parent,'done',{},cfg,1))
    decide(s,parent,'resume',{},cfg,2)
    assert.throws(() => claim(s,parent,ctx,clear,cfg,3))
    assert.equal(claim(s,parent,scope,clear,cfg,4).decision,'allow')
    decide(s,parent,'done',{},cfg,5)
    decide(s,child,'resume',{},cfg,6)
    fs.rmdirSync(dir)
    assert.equal(claim(s,child,scope,clear,cfg,7).why,'workspace changed')
  } finally { fs.rmSync(dir,{recursive:true,force:true}) }
})
