import assert from 'node:assert/strict'
import test, { after } from 'node:test'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'

const root = fs.mkdtempSync(path.join(os.tmpdir(),'NotNow updates '))
after(() => fs.rmSync(root,{recursive:true,force:true,maxRetries:5}))
process.env.NOTNOW_HOME = path.join(root,'state')
process.env.NOTNOW_AGENT_HOME = path.join(root,'profiles')
const {gitAt, applyAppUpdate, appInfo, checkAppUpdate, downloadSkill} = await import('../src/updates.js')
const {install, checkManagedSkills, updateManagedSkills, uninstall} = await import('../src/install.js')

function git(directory, ...args) {
  return gitAt(directory,args)
}

test('app updates fast-forward the official checkout and preserve user files',()=>{
  const upstream=path.join(root,'upstream')
  const client=path.join(root,'client')
  git(root,'init','--initial-branch=main',upstream)
  function save(dir,name,content) {
    fs.writeFileSync(path.join(dir,name),content)
    git(dir,'add','-f','--',name)
    git(dir,'-c','user.name=fixture','-c','user.email=test@example.com','commit','-m','Test '+name)
  }
  save(upstream,'version','original')
  git(root,'clone','--',upstream,client)
  assert.equal(appInfo(client).supported,false)
  git(client,'remote','set-url','origin','https://github.com/Riyoway/NotNow.git')
  assert.equal(appInfo(client).supported,true)
  const check=()=>checkAppUpdate(client,gitAt,upstream)
  assert.equal(check().state,'current')
  const offline=checkAppUpdate(client,(directory,args)=> {
    if (args.includes('ls-remote')) throw new Error('offline')
    return gitAt(directory,args)
  },upstream)
  assert.equal(offline.state,'unavailable')
  fs.writeFileSync(path.join(client,'notes'),'local')
  save(upstream,'version','second')
  assert.equal(check().state,'available')
  fs.writeFileSync(path.join(client,'version'),'edited')
  assert.equal(check().state,'blocked')
  assert.throws(()=>applyAppUpdate(client,gitAt,upstream),{code:'dirtyCheckout'})
  assert.equal(fs.readFileSync(path.join(client,'version'),'utf8'),'edited')
  git(client,'restore','version')
  assert.equal(applyAppUpdate(client,gitAt,upstream).changed,true)
  assert.equal(fs.readFileSync(path.join(client,'notes'),'utf8'),'local')
  assert.equal(fs.readFileSync(path.join(client,'version'),'utf8'),'second')
  assert.equal(applyAppUpdate(client,gitAt,upstream).changed,false)
  assert.equal(check().state,'current')
  fs.appendFileSync(path.join(client,'.git','info','exclude'),'\n/private-note\n')
  fs.writeFileSync(path.join(client,'private-note'),'untracked data')
  save(upstream,'private-note','upstream file')
  assert.throws(()=>applyAppUpdate(client,gitAt,upstream),{code:'gitFailed'})
  assert.equal(fs.readFileSync(path.join(client,'private-note'),'utf8'),'untracked data')
  git(client,'checkout','--detach')
  assert.equal(appInfo(client).supported,false)
  git(client,'checkout','main')
  save(client,'local-file','personal commit')
  save(upstream,'version','third')
  assert.throws(()=>applyAppUpdate(client,gitAt,upstream),{code:'divergedCheckout'})
  assert.equal(fs.readFileSync(path.join(client,'local-file'),'utf8'),'personal commit')
})

test('skill updater changes managed originals and keeps manually edited or external copies',async ()=>{
  install(['universal','claude'])
  const managed=path.join(process.env.NOTNOW_AGENT_HOME,'.agents','skills','notnow','SKILL.md')
  const edited=path.join(process.env.NOTNOW_AGENT_HOME,'.claude','skills','notnow','SKILL.md')
  fs.appendFileSync(edited,'\nPersonal customization\n')
  const latest='---\nname: notnow\n---\n\n# Update fixture\n'
  const content=await downloadSkill(async (url,options)=>{
    assert.equal(new URL(url).host,'raw.githubusercontent.com')
    assert.equal(options.redirect,'error')
    return new Response(latest)
  })
  assert.deepEqual(checkManagedSkills(content),{available:1,current:0,preserved:1,missing:0})
  assert.deepEqual(updateManagedSkills(content),{updated:1,current:0,preserved:1,missing:0})
  assert.equal(fs.readFileSync(managed,'utf8'),latest)
  assert.match(fs.readFileSync(edited,'utf8'),/Personal customization/)
  assert.deepEqual(updateManagedSkills(content),{updated:0,current:1,preserved:1,missing:0})
  assert.deepEqual(checkManagedSkills(Buffer.from(latest.replaceAll('\n','\r\n'))),{
    available:0,current:1,preserved:1,missing:0
  })
  const result=uninstall()
  assert.ok(result.removed.includes(managed))
  assert.ok(result.preserved.includes(edited))
  assert.equal(fs.existsSync(edited),true)
  assert.equal(fs.existsSync(managed),false)
  await assert.rejects(downloadSkill(async()=>new Response('<html>')), {code:'skillDownloadFailed'})
})
