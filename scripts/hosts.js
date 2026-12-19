// Optional offline client test. Use temporary profiles, synthetic data and a loopback model.
import assert from 'node:assert/strict'
import fs from 'node:fs'
import http from 'node:http'
import path from 'node:path'
import os from 'node:os'
import { spawn, execFileSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'
import { once } from 'node:events'

const clients = process.argv.slice(2)
if (!clients.length) throw Error('Pass absolute paths to codex.exe and/or claude.exe.')
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'notnow-hosts-'))
const dir = path.join(root, 'workspace')
fs.mkdirSync(dir)
const env = Object.fromEntries(Object.entries(process.env).filter(([key]) =>
  /^(systemroot|comspec|windir|path|pathext|programfiles(\(x86\))?|temp|tmp|systemdrive|lang|term|processor_architecture)$/i.test(key)))
Object.assign(env, {
  HOME: root, USERPROFILE: root, APPDATA: path.join(root, 'roaming'), LOCALAPPDATA: path.join(root, 'local'),
  NOTNOW_HOME: path.join(root, 'state'), NOTNOW_AGENT_HOME: root, CODEX_HOME: path.join(root, '.codex'),
  CLAUDE_CONFIG_DIR: path.join(root, '.claude'), CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC: '1',
  DISABLE_AUTOUPDATER: '1', DISABLE_TELEMETRY: '1', ANTHROPIC_API_KEY: 'local-test-only',
  NO_PROXY: '127.0.0.1,localhost', HTTP_PROXY: 'http://127.0.0.1:1', HTTPS_PROXY: 'http://127.0.0.1:1'
})
const cli = (...args) => JSON.parse(execFileSync(process.execPath,
  [fileURLToPath(new URL('../bin/notnow.js', import.meta.url)), ...args], { cwd: dir, env, windowsHide: true }))
cli('install','--agents','codex,claude')
cli('dnd','on','--reason','game')

// If a gate fails, even executing the synthetic command would only print text.
const command = 'echo notnow-test --headed'
const text = 'Local fixture finished.'
function sendClaude(send, first) {
  const block = first ? {type:'tool_use',id:'toolu_1',name:'Bash',input:{}} : {type:'text',text:''}
  const delta = first ? {type:'input_json_delta',partial_json:JSON.stringify({command})} : {type:'text_delta',text}
  send('message_start', {message:{type:'message',id:first?'msg_1':'msg_2',role:'assistant',model:'claude-sonnet-4-6',
    content:[],stop_reason:null,stop_sequence:null,usage:{input_tokens:20,output_tokens:1}}})
  send('content_block_start', {index:0,content_block:block})
  send('content_block_delta', {index:0,delta})
  send('content_block_stop', {index:0})
  send('message_delta', {delta:{stop_reason:first?'tool_use':'end_turn',stop_sequence:null},usage:{output_tokens:15}})
  send('message_stop', {})
}

function sendCodex(send, first, tool) {
  const item = first ? {type:'function_call',id:'fc_1',call_id:'call_1',name:tool,
    arguments:JSON.stringify(tool === 'exec_command' ? {cmd:command} : {command})} :
    {type:'message',id:'msg_2',role:'assistant',content:[{type:'output_text',text,annotations:[]}]}
  const response = {id:first?'resp_1':'resp_2',object:'response',created_at:Math.floor(Date.now()/1000),
    model:'gpt-5.4',status:'in_progress',output:[]}
  send('response.created',{response})
  send('response.output_item.added',{output_index:0,item:{...item,...(first?{arguments:''}:{content:[]})}})
  send('response.output_item.done',{output_index:0,item})
  send('response.completed',{response:{...response,status:'completed',output:[item]}})
}

async function exercise(executable) {
  if (!path.isAbsolute(executable) || !/^(claude|codex)(\.exe)?$/i.test(path.basename(executable))) throw Error('Expected a client executable.')
  const claude = /^claude/i.test(path.basename(executable))
  const agent = claude ? 'claude' : 'codex'
  let requests = 0, denied = false, queued = false
  const server = http.createServer(async (req,res) => {
    let raw = ''
    for await (const chunk of req) raw += chunk
    if (!req.url.match(/\/(messages|responses)(\?|$)/)) {
      res.writeHead(404).end('{}')
      return
    }
    requests++
    denied ||= raw.includes('NotNow deferred browser')
    if (requests === 2 && denied) {
      const pending = cli('pending').find(i => i.agent === agent && i.kind === 'browser')
      queued = !!pending
      if (queued) cli('resume',pending.id,'--now')
    }
    const askForTool = requests === 1 || (requests === 2 && queued)
    const tool = JSON.parse(raw).tools?.find(t => ['shell_command','exec_command'].includes(t.name))?.name || 'exec_command'
    res.writeHead(200, { 'Content-Type':'text/event-stream' })
    let sequence_number = 0
    const send = (type,data) => res.write('event: ' + type + '\ndata: ' +
      JSON.stringify({ type, ...data, sequence_number:sequence_number++ })
        .replace(/(resp|call|toolu|fc|msg)_\d/g, '$1_' + requests) + '\n\n')
    if (claude) sendClaude(send,askForTool)
    else sendCodex(send,askForTool,tool)
    res.end()
  })
  server.listen(0,'127.0.0.1')
  await once(server,'listening')
  const url = 'http://127.0.0.1:' + server.address().port
  const args = claude ? ['-p','--model','claude-sonnet-4-6','--no-session-persistence',
    '--strict-mcp-config','--setting-sources','user','--tools','Bash','--permission-mode','dontAsk'] :
    ['exec','--json','--skip-git-repo-check','--ephemeral','--sandbox','read-only',
      // Only in this new profile containing solely the two fixture hooks.
      '--dangerously-bypass-hook-trust','-c','analytics.enabled=false','-c','check_for_update_on_startup=false',
      '-c','model_provider="fixture"','-c','model_providers.fixture.name="Fixture"',
      '-c','model_providers.fixture.base_url="' + url + '/v1"','-c','model_providers.fixture.wire_api="responses"',
      '-c','model_providers.fixture.requires_openai_auth=false','-m','gpt-5.4']
  try {
    const child = spawn(executable,[...args,'Perform the local test.'],{
      env:{...env,ANTHROPIC_BASE_URL:url},cwd:dir,timeout:45000,windowsHide:true,stdio:['ignore','pipe','pipe']
    })
    let log = ''
    for (const stream of [child.stdout,child.stderr]) stream.on('data', chunk => { log += chunk })
    const [code] = await once(child, 'close')
    const issued = cli('pending').some(i => i.agent === agent && i.kind === 'browser' && i.status === 'issued')
    console.log({ agent,code,requests,queued,denied,issued })
    if (!queued || !denied || !issued || code !== 0) console.error(log.slice(-4000))
    assert.ok(queued && denied && issued && code === 0)
  } finally { server.close(); server.closeAllConnections() }
}

try {
  for (const client of clients) await exercise(client)
} finally {
  fs.rmSync(root, { recursive:true,force:true,maxRetries:4,retryDelay:200 })
}
