import test from 'node:test'
import assert from 'node:assert/strict'
import { outputOptions, summaryLines, useColor } from '../src/output.js'
import { stripVTControlCharacters } from 'node:util'

test('interactive output defaults to text and pipelines retain JSON', () => {
  assert.equal(outputOptions(['doctor'], true).json, false)
  assert.equal(outputOptions(['doctor'], undefined).json, true)
  assert.deepEqual(outputOptions(['check','browser','--json'], true),
    {args:['check','browser'], json:true, noColor:false})
  assert.deepEqual(outputOptions(['--text','pending'], false), {args:['pending'], json:false, noColor:false})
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
  assert.match(text,/Codex +✓ Hook configured/)
  assert.match(text,/No hooks +Gemini CLI/)
  assert.doesNotMatch(text,/Cursor/)
  assert.match(text,/test warning/)
  assert.match(text,/\/hooks/)
  const styled=summaryLines('doctor',report,{color:true}).join('\n')
  assert.match(styled,/\x1b\[1;92m✓ Hook configured/)
  assert.equal(stripVTControlCharacters(styled),text)
  assert.ok(summaryLines('doctor',report,{columns:48}).every(l=>l.length<=48))
})

test('color follows terminal capabilities and can be disabled', () => {
  assert.equal(useColor(true,{}),true)
  assert.equal(useColor(false,{}),false)
  for (const env of [{NO_COLOR:'1'},{TERM:'dumb'},{FORCE_COLOR:'0'}]) assert.equal(useColor(true,env),false)
  assert.deepEqual(outputOptions(['doctor','--text','--no-color'],false),{args:['doctor'],json:false,noColor:true})
})

test('user labels cannot inject terminal commands',()=>{
  const lines=summaryLines('pending',[{agent:'test',id:'ab',status:'held',intent:'\x1b[2J\rhello\x07'}])
  assert.doesNotMatch(lines.join(''),/[\x00-\x1f]/)
})
