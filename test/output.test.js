import test from 'node:test'
import assert from 'node:assert/strict'
import { outputOptions, summaryLines } from '../src/output.js'

test('interactive output defaults to text and pipelines retain JSON', () => {
  assert.equal(outputOptions(['doctor'], true).json, false)
  assert.equal(outputOptions(['doctor'], undefined).json, true)
  assert.deepEqual(outputOptions(['check','browser','--json'], true),
    {args:['check','browser'], json:true})
  assert.deepEqual(outputOptions(['--text','pending'], false), {args:['pending'], json:false})
})

test('doctor distinguishes shared skills from configured hooks and reports problems', () => {
  const report = {platform:'windows',probe:'ready',status:{enabled:true,protected:true,
    reasons:['recent','microphone'],mode:'all',cooling:[],missing:[],idle:false,cpu:31.3,gpu:18.4},
    agents:[
      {agent:'codex',skill:true,hook:'configured',detected:true},
      {agent:'claude',skill:true,hook:'configured',detected:true},
      {agent:'cursor',skill:true,hook:'absent',detected:false},
      {agent:'gemini',skill:true,hook:'absent',detected:true}
    ],issues:['test warning']}
  const text=summaryLines('doctor',report).join('\n')
  assert.match(text,/Protected/)
  assert.match(text,/microphone in use/)
  assert.match(text,/codex +Hook configured/)
  assert.match(text,/without hooks: gemini/)
  assert.doesNotMatch(text,/cursor/)
  assert.match(text,/test warning/)
  assert.match(text,/\/hooks/)
})
