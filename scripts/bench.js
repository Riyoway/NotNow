import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { performance } from 'node:perf_hooks'
import { execFileSync } from 'node:child_process'
import { fileURLToPath } from 'node:url'

const count = Number(process.argv[2] || 20)
if (!Number.isInteger(count) || count < 2 || count > 1000) throw Error('Supply 2 to 1000 samples.')
const root = fs.mkdtempSync(path.join(os.tmpdir(), 'notnow-bench-'))
process.env.NOTNOW_HOME = root
const { setup, sample, platform } = await import('../src/platform.js')
const { defaults } = await import('../src/config.js')
const cli = fileURLToPath(new URL('../bin/notnow.js', import.meta.url))
const run = (args, input) => JSON.parse(execFileSync(process.execPath, [cli, ...args],
  { input: JSON.stringify(input), windowsHide:true, encoding:'utf8' }))
function measure(name, fn) {
  fn()
  const times = []
  for (let i = 0; i < count; i++) {
    const start = performance.now()
    fn()
    times.push(performance.now() - start)
  }
  times.sort((a,b) => a-b)
  const quantile = p => +times[Math.ceil(p * count)-1].toFixed(1)
  console.log({ name, count, medianMs:quantile(.5), p95Ms:quantile(.95) })
}
try {
  console.log({ platform, os:os.release(), node:process.version })
  const start = performance.now()
  const ready = setup() === 'ready'
  console.log({ ready, setupMs: Math.round(performance.now()-start) })
  if (ready) {
    for (const heavy of [false,true]) measure(heavy ? 'probe + load' : 'probe', () => {
      const result = sample(defaults,heavy)
      if (result.unavailable || result.idleMs == null) throw Error('Missing activity sample.')
    })
  }

  const check = command => run(['hook','codex','PreToolUse'],{
    tool_name:'Bash',session_id:'bench',tool_input:{command}
  })
  run(['disable'])
  measure('disabled hook', () => { if (check('cargo build --release').hookSpecificOutput) throw Error('Unexpected denial.') })
  run(['enable'])
  if (ready) {
    // The benchmark's own Node process stands in for a running game in this isolated home.
    fs.writeFileSync(path.join(root,'config.json'),JSON.stringify({games:['node'],autoGames:false}))
    measure('heavy hook, synthetic game', () => {
      if (check('cargo build --release').hookSpecificOutput?.permissionDecision !== 'deny') throw Error('Expected denial.')
    })
  }
  run(['dnd','on'])
  measure('safe hook', () => { if (check('git status').hookSpecificOutput) throw Error('Unexpected denial.') })
  measure('GUI denial', () => {
    if (check('playwright test --headed').hookSpecificOutput?.permissionDecision !== 'deny') throw Error('Expected denial.')
  })
} finally { fs.rmSync(root, {recursive:true,force:true}) }
