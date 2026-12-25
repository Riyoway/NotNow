#!/usr/bin/env node
import path from 'node:path'

const input = process.argv.slice(2)
const output = ['hook','manage'].includes(input[0]) ? null : await import('../src/output.js')
const { args: argv, json, noColor } = output?.outputOptions(input, process.stdout.isTTY) ?? { args: input, json: true }
const [command = input.length === 0 && process.env.npm_command === 'exec' ? 'bootstrap' : 'help', ...args] = argv
if (command === 'hook' && args[2]) {
  if (!path.isAbsolute(args[2])) throw Error('Expected an absolute NotNow directory.')
  process.env.NOTNOW_HOME = args[2]
}
try {
  if (command === 'manage') {
    const { manage } = await import('../src/platform.js')
    const { config } = await import('../src/config.js')
    process.exitCode = manage(config(),args)
  } else {
    const result = command === 'hook'
      ? await (await import('../src/hooks.js')).runHook(args[0], args[1])
      : await (await import('../src/cli.js')).run(command, args)
    const text = json || command === 'hook'
      ? (typeof result === 'string' ? result : JSON.stringify(result, null, command === 'hook' ? 0 : 2))
      : output.summaryLines(command, result, {
          color: !noColor && output.useColor(process.stdout.isTTY),
          columns: process.stdout.columns
        }).join('\n')
    process.stdout.write(text + '\n')
  }
} catch (error) {
  console.error(output ? output.errorText(error.message, !json && !noColor && output.useColor(process.stderr.isTTY))
    : 'NotNow could not complete the request. ' + error.message)
  process.exitCode = 1
}
