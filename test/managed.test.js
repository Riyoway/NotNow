import test from 'node:test'
import assert from 'node:assert/strict'
import fs from 'node:fs'
import path from 'node:path'
import os from 'node:os'
import { spawn, execFileSync, spawnSync } from 'node:child_process'
import { once } from 'node:events'
import { setTimeout as wait } from 'node:timers/promises'
import { fileURLToPath } from 'node:url'
import { config } from '../src/config.js'

test('existing configs opt out and executable paths are never reduced to base names', () => {
  const old = config({games:['Demo.EXE']})
  assert.deepEqual(old.games,['demo'])
  assert.deepEqual(old.managedTools,[])
  assert.deepEqual(old.gameExecutables,[])
  for (const key of ['managedTools','gameExecutables']) {
    for (const p of ['ffmpeg.exe','C:\\tmp\\..\\ffmpeg.exe','\\\\remote\\app.exe','C:\\dir\\*.exe'])
      assert.throws(()=>config({[key]:[p]}))
  }
})

test('only a launched worker follows game start, exit and opt-out on Windows',
  {skip:process.platform !== 'win32',timeout:55000}, async t => {
    const root = fs.mkdtempSync(path.join(os.tmpdir(),'notnow controlled '))
    const cli = fileURLToPath(new URL('../bin/notnow.js',import.meta.url))
    const env = {...process.env,NOTNOW_HOME:root}
    const opts = {cwd:root,windowsHide:true,encoding:'utf8',env}
    const worker = path.join(root,'ffmpeg.exe')
    const game = path.join(root,'NotNowSimulation.exe')
    const settings = path.join(root,'config.json')
    const write = (file,content='') => fs.writeFileSync(path.join(root,file),content)
    const report = label => {
      try { return fs.readFileSync(path.join(root,label+'.txt'),'utf8').trim() } catch { return '' }
    }
    const until = async (label,expected) => {
      for (let i=0;i<90;i++) {
        if (report(label) === expected) return
        await wait(100)
      }
      assert.equal(report(label),expected,label)
    }
    const children = []
    function launch(exe,args) {
      const child = spawn(exe,args,opts)
      let stderr = ''
      child.stderr.on('data',chunk=>{ stderr+=chunk })
      const exit = once(child,'close').then(([code])=>({code,stderr}))
      children.push(exit)
      return exit
    }
    try {
      execFileSync(process.execPath,[cli,'setup'],opts)
      write('Fixture.cs',String.raw`using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
class Fixture {
    static int Main(string[] args) {
        var timer=Stopwatch.StartNew();
        string label=args[0];
        if (label=="args") { Console.WriteLine(String.Join("|",args)); return 7; }
        var self=Process.GetCurrentProcess();
        string last="";
        while(timer.ElapsedMilliseconds<45000 && !File.Exists("stop") && !File.Exists(label+".exit")) {
            self.Refresh();
            var current=self.PriorityClass.ToString();
            if (last!=current) { File.WriteAllText(label+".txt",current); last=current; }
            Thread.Sleep(100);
        }
        return 0;
    }
}`)
      const compiler=path.join(process.env.SystemRoot,'Microsoft.NET/Framework64/v4.0.30319/csc.exe')
      execFileSync(compiler,['/nologo','/out:'+worker,'Fixture.cs'],opts)
      fs.copyFileSync(worker,game)
      const cfg = {autoGames:false,gameExecutables:[game],managedTools:[worker],mode:'game-running',cooldownSeconds:0}
      const manage = [cli,'manage',worker]
      assert.equal(spawnSync(process.execPath,[...manage,'args'],opts).status,1)
      write('config.json',JSON.stringify({...cfg,games:['ffmpeg.exe']}))
      assert.equal(spawnSync(process.execPath,[...manage,'args'],opts).status,1)
      write('config.json',JSON.stringify(cfg))
      const echoed = spawnSync(process.execPath,[...manage,'args','--json','a b\\','c"d',''],opts)
      assert.equal(echoed.status,7,echoed.stderr)
      assert.equal(echoed.stdout.trim(),'args|--json|a b\\|c"d|')
      launch(worker,['unmanaged'])
      launch(process.execPath,[...manage,'worker'])
      await until('worker','Normal')
      await until('unmanaged','Normal')
      const decision = () => JSON.parse(execFileSync(process.execPath,[cli,'check','heavy'],opts)).decision
      assert.equal(decision(),'allow')
      const first = launch(game,['game'])
      await until('worker','BelowNormal')
      assert.equal(decision(),'defer')
      assert.equal(report('game'),'Normal')
      assert.equal(report('unmanaged'),'Normal')
      write('game.exit')
      await first
      await until('worker','Normal')
      assert.equal(decision(),'allow')
      launch(game,['game2'])
      await until('worker','BelowNormal')
      fs.writeFileSync(settings,JSON.stringify({...cfg,managedTools:[]}))
      await until('worker','Normal')
      assert.equal(report('game2'),'Normal')
      assert.equal(report('unmanaged'),'Normal')
    } finally {
      write('stop')
      const results = await Promise.all(children)
      fs.rmSync(root,{force:true,recursive:true,maxRetries:3})
      for (const {code,stderr} of results) assert.equal(code,0,stderr)
    }
  })
