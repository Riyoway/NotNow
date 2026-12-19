#!/usr/bin/env node
import path from 'node:path'

const [command = 'help', ...args] = process.argv.slice(2)
if (command === 'hook' && args[2]) {
  if (!path.isAbsolute(args[2])) throw Error('Expected an absolute NotNow directory.')
  process.env.NOTNOW_HOME = args[2]
}
try {
  const result = command === 'hook'
    ? await (await import('../src/hooks.js')).runHook(args[0], args[1])
    : (await import('../src/cli.js')).run(command, args)
  process.stdout.write(typeof result === 'string' ? result + '\n' :
    JSON.stringify(result, null, command === 'hook' ? 0 : 2) + '\n')
} catch (error) {
  console.error('NotNow could not complete the request. ' + error.message)
  process.exitCode = 1
}
