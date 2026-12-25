import test, { after } from 'node:test'
import assert from 'node:assert/strict'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { spawnSync, execFile } from 'node:child_process'
import { promisify } from 'node:util'

const root = fs.mkdtempSync(path.join(os.tmpdir(), 'notnow integration '))
after(() => fs.rmSync(root,{recursive:true,force:true,maxRetries:3}))
const home = process.env.NOTNOW_HOME = path.join(root,'state')
const profile = process.env.NOTNOW_AGENT_HOME = path.join(root,'user profile')
const cli = fileURLToPath(new URL('../bin/notnow.js',import.meta.url))
const { hook } = await import('../src/hooks.js')
const { adapters } = await import('../src/adapters.js')
const { loadState, transaction } = await import('../src/store.js')
const { sample, setup, platform } = await import('../src/platform.js')
const { defaults } = await import('../src/config.js')
const fresh = {game:false,runningGame:false,meeting:false,broadcast:false,media:false,microphone:false,
  fullscreen:false,shell:5,idleMs:150000}
const invoke = (args, input, env = process.env) => spawnSync(process.execPath,[cli,...args],
  {input,env,encoding:'utf8',windowsHide:true,cwd:root})
function run(...args) {
  const r = invoke(args)
  assert.equal(r.status,0,r.stderr)
  return JSON.parse(r.stdout)
}
function write(target, data) {
  fs.mkdirSync(path.dirname(target),{recursive:true})
  fs.writeFileSync(target,JSON.stringify(data))
}
const read = target => JSON.parse(fs.readFileSync(target,'utf8'))
const payload = (session, command = 'playwright test --headed') => ({
  cwd:root,session_id:session,tool_name:'Bash',tool_input:{command}
})

test('non-Windows installers reject the package and hooks before creating local state', () => {
  const platformRoot = path.join(root,'unsupported')
  const env = {...process.env, NOTNOW_HOME:path.join(platformRoot,'state'),
    NOTNOW_AGENT_HOME:path.join(platformRoot,'profile')}
  const preinstall = new URL('../scripts/check-install-platform.js',import.meta.url).href
  const app = new URL('../bin/notnow.js',import.meta.url).href
  for (const platform of ['linux','darwin']) {
    const mock = 'Object.defineProperty(process,"platform",{value:'+JSON.stringify(platform)+'});'
    for (const [entry, args] of [[preinstall,[]],[app,['install','--agents','universal']],[app,['setup']],[app,['bootstrap']]]) {
      const code = mock + 'await import('+JSON.stringify(entry)+')'
      const r = spawnSync(process.execPath,['--input-type=module','-e',code,'--',cli,...args],
        {cwd:root,env,windowsHide:true,encoding:'utf8'})
      assert.equal(r.status,1,r.stderr)
      assert.match(r.stderr,/NotNow (requires|supports) Windows/)
    }
  }
  assert.equal(fs.existsSync(platformRoot),false)
})

test('Windows install can prepare the detector before any agent is installed', {skip:platform!=='windows'}, () => {
  const empty = path.join(root,'no-agents')
  const env = {...process.env, NOTNOW_HOME:path.join(empty,'state'), NOTNOW_AGENT_HOME:path.join(empty,'profile')}
  const result = invoke(['install','--no-launch','--json'],undefined,env)
  assert.equal(result.status,0,result.stderr)
  const output=JSON.parse(result.stdout)
  assert.deepEqual(output.agents,[])
  assert.equal(output.probe,'ready')
  assert.match(output.next,/No supported agents/)
  assert.equal(fs.existsSync(path.join(env.NOTNOW_HOME,'probe.exe')),true)
})

test('Windows desktop setup leaves detected agents untouched until GUI confirmation', {skip:platform!=='windows'}, () => {
  const isolated=path.join(root,'desktop-setup')
  const env={...process.env, NOTNOW_HOME:path.join(isolated,'state'), NOTNOW_AGENT_HOME:path.join(isolated,'profile')}
  const codex=path.join(env.NOTNOW_AGENT_HOME,'.codex')
  fs.mkdirSync(codex,{recursive:true})
  const result=invoke(['setup-desktop','--json'],undefined,env)
  assert.equal(result.status,0,result.stderr)
  const output=JSON.parse(result.stdout)
  assert.equal(output.agentPicker,true)
  assert.equal(output.desktop.startup,true)
  assert.equal(output.desktop.shortcut,true)
  assert.equal(fs.existsSync(path.join(codex,'hooks.json')),false)
  assert.equal(fs.existsSync(path.join(env.NOTNOW_AGENT_HOME,'.agents')),false)
})

test('Windows setup keeps ordinary samples identity-free and can identify the foreground for the overlay',
  {skip:platform!=='windows'}, t => {
  assert.equal(setup(),'ready')
  for (const pressure of [false,true]) {
    const data = sample(defaults,pressure)
    assert.equal(data.unavailable,undefined)
    assert.ok(data.idleMs>=0)
    assert.ok(Number.isInteger(data.shell))
    assert.ok(Object.values(data).every(value => ['boolean','number'].includes(typeof value) || value === null))
    if (!pressure) assert.equal(data.cpu,undefined)
    else assert.ok(data.cpu>=0 && data.cpu<=100)
  }
  const gaming = sample({...defaults,games:['node'],autoGames:false},true,false,{hook:true})
  assert.equal(gaming.runningGame,true)
  assert.equal(gaming.cpu,undefined)
  assert.equal(gaming.gpu,undefined)
  const active = sample(defaults,false,false,{foregroundDetails:true})
  assert.equal(active.unavailable,undefined)
  if (!active.foregroundExe) {
    t.diagnostic('The test session did not expose a foreground process')
    return
  }
  assert.ok(active.foregroundApp)
  assert.equal(path.basename(active.foregroundExe),active.foregroundExe)
  const matched = sample({...defaults,games:[active.foregroundExe.toLowerCase().replace(/\.exe$/,'')]},
    false,false,{foregroundDetails:true})
  if (matched.foregroundExe === active.foregroundExe) {
    assert.equal(matched.gameMatch,'manual')
    assert.equal(matched.game,true)
  }
})

test('every native adapter denies a busy GUI call and allows file work without probing', () => {
  for (const [agent,spec] of Object.entries(adapters)) {
    if (!spec.event) continue
    const options = agent === 'copilot' ? { cwd:root,sessionId:'adapter',toolName:'powershell',
      toolArgs:JSON.stringify({command:'Start-Process notepad.exe'}) } :
      {...payload('adapter'),tool_name:agent === 'cursor'?'Shell':agent === 'gemini'?'run_shell_command':'Bash'}
    const deny = hook(agent,spec.event,options,()=>({...fresh,game:true}))
    const decision = deny.hookSpecificOutput?.permissionDecision || deny.permissionDecision || deny.permission || deny.decision
    assert.equal(decision,'deny',agent)
    const allow = hook(agent,spec.event,{tool_name:'Write',tool_input:{content:'click mouse'}},()=>assert.fail('unexpected probe'))
    assert.deepEqual(allow,spec.pass || {})
    if (!spec.prompt) continue
    const turn = {session_id:'adapter',cwd:root,prompt:'sensitive prompt'}
    assert.deepEqual(hook(agent,spec.prompt,turn,()=>fresh),{})
    transaction(s => { s.until = {} })
    const message = hook(agent,spec.prompt,turn,(cfg,pressure) => { assert.equal(pressure,false); return fresh })
    assert.equal(message.hookSpecificOutput.hookEventName,spec.prompt)
    assert.ok(message.hookSpecificOutput.additionalContext.includes('pending'))
    assert.deepEqual(hook(agent,spec.prompt,turn,()=>fresh),{})
  }
  assert.equal(JSON.stringify(loadState()).includes('sensitive prompt'),false)
})

test('parallel agents share a queue, duplicates collapse and immediate approvals are single use', async () => {
  run('dnd','on','--reason','game')
  const sub = async session => {
    const {stdout} = await promisify(execFile)(process.execPath,[cli,'defer','gui','--intent','Review app',
      '--agent','agent','--task',session],{cwd:root,windowsHide:true,timeout:25000})
    return JSON.parse(stdout)
  }
  const results = await Promise.all(Array.from({length:8},(_,i)=>sub('work'+(i%5))))
  assert.equal(new Set(results.map(i=>i.id)).size,5)
  assert.equal(run('pending').filter(i=>i.agent==='agent').length,5)
  const id = results[0].id
  run('resume',id,'--now')
  const attempt = async () => JSON.parse((await promisify(execFile)(process.execPath,
    [cli,'claim',id,'--agent','agent','--task','work0'],{cwd:root,windowsHide:true})).stdout)
  const claims = await Promise.all([attempt(),attempt()])
  assert.equal(claims.filter(i=>i.decision==='allow').length,1)
  assert.equal(run('done',id).status,'done')
  assert.equal(run('pending').some(i=>i.id===id),false)
  assert.equal(run('pending','--all').some(i=>i.id===id),true)
})

test('deferred hooks persist without a raw command, accept a fresh matching retry and respect manual controls', () => {
  run('dnd','on','--reason','streaming','--for','45m')
  const sensitive = 'private-' + Date.now()
  const body = JSON.stringify(payload('unique-session','chrome.exe https://example.org/' + sensitive))
  const request = () => JSON.parse(invoke(['hook','claude','PreToolUse'],body).stdout)
  assert.equal(request().hookSpecificOutput.permissionDecision,'deny')
  const item = run('pending').find(i=>i.agent==='claude' && i.reasons.includes('dnd'))
  assert.ok(item.requiresApproval)
  const raw = fs.readFileSync(path.join(home,'state.json'),'utf8')
  for (const value of [sensitive,'unique-session','chrome.exe']) assert.equal(raw.includes(value),false)
  run('hold',item.id)
  assert.match(request().hookSpecificOutput.permissionDecisionReason,/held/)
  run('remind',item.id)
  run('resume',item.id,'--after')
  assert.match(request().hookSpecificOutput.permissionDecisionReason,/waiting for clearance/)
  run('resume',item.id,'--now')
  assert.deepEqual(request(),{})
  assert.match(request().hookSpecificOutput.permissionDecisionReason,/issued/)
  run('done',item.id)
  run('disable')
  assert.deepEqual(request(),{})
  run('enable')
  assert.equal(request().hookSpecificOutput.permissionDecision,'deny')
  run('dnd','off')
})

test('text and JSON flags apply to CLI output without changing hook responses', () => {
  const data=run('pending','--json')
  assert.ok(Array.isArray(data))
  const text=invoke(['pending','--text'],undefined,{...process.env,NOTNOW_HOME:path.join(root,'empty')})
  assert.equal(text.status,0)
  assert.match(text.stdout,/No matching operations/)
  assert.throws(()=>JSON.parse(text.stdout))
  const result=invoke(['hook','codex','PreToolUse'],JSON.stringify(payload('format','git status')))
  assert.deepEqual(JSON.parse(result.stdout),{})
})

test('invalid inputs produce clean hook responses and never turn into approval', () => {
  const invalid = 'private invalid input'
  const result = invoke(['hook','codex','PreToolUse'],invalid)
  assert.equal(result.status,0)
  assert.equal(JSON.parse(result.stdout).hookSpecificOutput.permissionDecision,'deny')
  assert.ok(!result.stdout.includes(invalid))
  assert.deepEqual(JSON.parse(invoke(['hook','codex','UserPromptSubmit'],invalid).stdout),{})
  assert.notEqual(invoke(['resume','bad','--now','--after']).status,0)
  const broken = path.join(root,'invalid')
  write(path.join(broken,'state.json'),{version:2})
  const fail = invoke(['hook','claude','PreToolUse'],JSON.stringify(payload('test')),{...process.env,NOTNOW_HOME:broken})
  assert.equal(JSON.parse(fail.stdout).hookSpecificOutput.permissionDecision,'deny')
  assert.deepEqual(read(path.join(broken,'state.json')),{version:2})
})

test('install accepts PowerShell npm shim lists and rejects empty or invalid selections', () => {
  const selected = ['codex','claude']
  assert.deepEqual(run('install','--agents','codex claude').agents,selected)
  for (const list of ['codex,claude','codex, claude',' codex  claude ']) {
    const repeat = run('install','--agents',list)
    assert.deepEqual(repeat.agents,selected)
    assert.deepEqual(repeat.added,[])
  }
  run('uninstall')
  for (const list of ['', ' , ', 'codex invalid']) {
    assert.notEqual(invoke(['install','--agents',list]).status,0)
    assert.equal(fs.existsSync(path.join(profile,'.codex/hooks.json')),false)
  }
})

test('install preserves unrelated hooks and skills across auto-detection, repeats, edits and uninstall', () => {
  const codex = path.join(profile,'.codex/hooks.json')
  const claude = path.join(profile,'.claude/settings.json')
  const userSkill = path.join(profile,'.agents/skills/notnow/SKILL.md')
  const other = {matcher:'Bash',hooks:[{type:'command',command:'echo existing'}]}
  const original = {hooks:{PreToolUse:[other],Stop:[]},description:'prior'}
  write(codex,original)
  write(claude,{model:'existing',hooks:{UserPromptSubmit:[]}})
  write(userSkill,'my own skill')
  const response = run('install')
  assert.deepEqual(response.agents.sort(),['claude','codex'])
  assert.ok(response.preserved.includes(userSkill))
  assert.deepEqual(run('install').added,[])
  assert.equal(read(codex).hooks.PreToolUse.length,2)
  const edited = read(claude)
  const {command,args} = edited.hooks.PreToolUse[0].hooks[0]
  const launched = spawnSync(command,args,{cwd:root,windowsHide:true,input:JSON.stringify(payload('installed','notepad.exe')),encoding:'utf8'})
  assert.equal(launched.status,0,launched.stderr)
  edited.hooks.PreToolUse.push(other)
  edited.after = 'edited'
  write(claude,edited)
  run('uninstall')
  assert.deepEqual(read(codex),original)
  assert.deepEqual(read(claude),{model:'existing',hooks:{UserPromptSubmit:[],PreToolUse:[other]},after:'edited'})
  assert.equal(read(userSkill),'my own skill')
  assert.equal(fs.existsSync(path.join(profile,'.claude/skills/notnow/SKILL.md')),false)
  assert.deepEqual(run('uninstall').removed,[])
})

test('new configurations are removed, edited skills survive, and malformed settings block writes', () => {
  const target = path.join(profile,'.gemini/settings.json')
  write(target,{hooks:{BeforeAgent:'other'}})
  assert.notEqual(invoke(['install','--agents','copilot,gemini']).status,0)
  const copilot = path.join(profile,'.copilot/hooks/notnow.json')
  assert.equal(fs.existsSync(copilot),false)
  fs.unlinkSync(target)
  run('install','--agents','copilot,gemini,cursor,opencode,cline,roo,windsurf')
  assert.equal(read(copilot).hooks.preToolUse[0].exec,process.execPath)
  assert.ok(read(target).hooks.BeforeTool)
  const modified = path.join(profile,'.cline/skills/notnow/SKILL.md')
  fs.appendFileSync(modified,'local edits')
  assert.ok(run('uninstall').preserved.includes(modified))
  for (const name of [target,copilot,path.join(profile,'.cursor/hooks.json')]) assert.ok(!fs.existsSync(name))
  assert.ok(fs.readFileSync(modified,'utf8').endsWith('local edits'))
  assert.ok(!fs.existsSync(path.join(profile,'.cursor')))
  assert.ok(!fs.existsSync(path.join(profile,'.copilot')))
})

test('settings that cannot round-trip stay untouched', () => {
  const target = path.join(profile,'.gemini/settings.json')
  for (const text of ['{"a":1,"a":2}', '{"id":9007199254740993}', '{// comment\n"hooks":{}}']) {
    fs.writeFileSync(target,text)
    assert.notEqual(invoke(['install','--agents','gemini']).status,0)
    assert.equal(fs.readFileSync(target,'utf8'),text)
  }
})

test('tampered helpers are rejected before launch', {skip:platform!=='windows'}, () => {
  fs.appendFileSync(path.join(home,'probe.exe'),'changed')
  assert.match(sample(defaults).unavailable,/probe changed/)
})

test('quiet work survives corrupt state, failed probes and config errors across adapters', () => {
  const dir = path.join(root,'damaged')
  const env = {...process.env,NOTNOW_HOME:dir}
  write(path.join(dir,'state.json'),{version:99})
  for (const [agent,spec] of Object.entries(adapters)) {
    if (!spec.event) continue
    const request = body => {
      const r = invoke(['hook',agent,spec.event],JSON.stringify(body),env)
      assert.equal(r.status,0,r.stderr)
      return JSON.parse(r.stdout)
    }
    assert.deepEqual(request(payload('ok','git diff')),spec.pass || {})
    assert.deepEqual(request({tool_name:'Edit',tool_input:{}}),spec.pass || {})
    assert.deepEqual(request(payload('ok','playwright test one.spec.ts --workers=1')),spec.pass || {})
    assert.match(JSON.stringify(request(payload('fail','cargo build --release'))),/notnow doctor/)
    if (spec.prompt) assert.deepEqual(JSON.parse(invoke(['hook',agent,spec.prompt],'{}',env).stdout),{})
  }
  write(path.join(dir,'config.json'),{mode:'invalid'})
  const ask = cmd => JSON.parse(invoke(['hook','codex','PreToolUse'],JSON.stringify(payload('bad',cmd)),env).stdout)
  assert.deepEqual(ask('node --test'),{})
  assert.equal(ask('start notepad').hookSpecificOutput.permissionDecision,'deny')
  assert.deepEqual(read(path.join(dir,'state.json')),{version:99})
  const broken = () => { throw Error('failed detector') }
  assert.throws(()=>hook('codex','PreToolUse',payload('probe-failed','cargo build'),broken),/failed detector/)
  assert.deepEqual(hook('codex','PreToolUse',payload('probe-failed','git status'),broken),{})
})

test('concurrent hook retries consume only one approval and keep hints out of the queue',async()=>{
  const dir=path.join(root,'concurrent-hooks')
  const env={...process.env,NOTNOW_HOME:dir}
  write(path.join(dir,'state.json'),{version:1,enabled:true,dnd:{reason:'game'},until:{},items:[]})
  const body=JSON.stringify(payload('race','cargo build --release'))
  const ask=()=>new Promise((resolve,reject)=>{
    const child=execFile(process.execPath,[cli,'hook','codex','PreToolUse'],{env,cwd:root,windowsHide:true},
      (err,stdout)=>err ? reject(err) : resolve(JSON.parse(stdout)))
    child.stdin.end(body)
  })
  const denials=await Promise.all([ask(),ask(),ask()])
  for (const r of denials) assert.match(r.hookSpecificOutput.permissionDecisionReason,/cargo check/)
  const state=read(path.join(dir,'state.json'))
  assert.equal(state.items.length,1)
  assert.doesNotMatch(JSON.stringify(state),/cargo|release/)
  assert.equal(invoke(['resume',state.items[0].id,'--now'],undefined,env).status,0)
  const retries=await Promise.all([ask(),ask()])
  assert.equal(retries.filter(r=>!r.hookSpecificOutput).length,1)
})
