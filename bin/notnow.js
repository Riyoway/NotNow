#!/usr/bin/env node
import path from 'node:path'

const input = process.argv.slice(2)
const output = input[0] === 'hook' ? null : await import('../src/output.js')
const { args: argv, json } = output?.outputOptions(input, process.stdout.isTTY) ?? { args: input, json: true }
const [command = 'help', ...args] = argv
if (command === 'hook' && args[2]) {
  if (!path.isAbsolute(args[2])) throw Error('Expected an absolute NotNow directory.')
  process.env.NOTNOW_HOME = args[2]
}
try {
  const result = command === 'hook'
    ? await (await import('../src/hooks.js')).runHook(args[0], args[1])
    : (await import('../src/cli.js')).run(command, args)
  const text = typeof result === 'string' ? result : json
    ? JSON.stringify(result, null, command === 'hook' ? 0 : 2)
    : output.summaryLines(command, result).join('\n').replace(/[\x00-\x09\x0b-\x1f\x7f-\x9f]/g, '')
  process.stdout.write(text + '\n')
} catch (error) {
  console.error('NotNow could not complete the request. ' + error.message)
  process.exitCode = 1
}
