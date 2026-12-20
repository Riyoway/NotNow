if (process.platform !== 'win32') {
  console.error('NotNow requires Windows. Install the npm package from Windows, for example in PowerShell.')
  process.exitCode = 1
}
