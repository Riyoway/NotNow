import fs from 'node:fs'
import path from 'node:path'
import { spawnSync } from 'node:child_process'
import { randomUUID } from 'node:crypto'
import { fileURLToPath } from 'node:url'
import { locked } from './store.js'

export const official = 'https://github.com/Riyoway/NotNow.git'
const branch = 'refs/heads/main'
const skillURL = 'https://raw.githubusercontent.com/Riyoway/NotNow/main/skills/notnow/SKILL.md'
const checkout = fileURLToPath(new URL('..', import.meta.url))
const maxSkillBytes = 256 * 1024
const fullCommit = /^[a-f0-9]{40}$/
const httpsOnly = ['-c','protocol.allow=never','-c','protocol.https.allow=always','-c','http.followRedirects=false']

export class UpdateError extends Error {
  constructor(code) { super(code); this.code = code }
}

export function gitAt(directory, args, timeout = 12000) {
  const r = spawnSync('git', ['-c','core.hooksPath=/dev/null','-c','merge.autoStash=false',...args], {
    cwd:directory, encoding:'utf8', windowsHide:true, timeout, maxBuffer:512 * 1024,
    env:{...process.env, GIT_TERMINAL_PROMPT:'0', GCM_INTERACTIVE:'never'}
  })
  if (r.error?.code === 'ENOENT') throw new UpdateError('gitMissing')
  if (r.error || r.status !== 0) throw new UpdateError('gitFailed')
  return r.stdout.trim()
}

function sourceInfo(directory, git) {
  // Check the actual source root. A packed install may live inside an unrelated worktree.
  if (!fs.existsSync(path.join(directory,'.git'))) return { supported:false }
  const head = git(directory, ['rev-parse','--verify','HEAD'])
  const currentBranch = git(directory, ['rev-parse','--symbolic-full-name','HEAD'])
  const origin = git(directory, ['remote','get-url','origin'])
  const supported = currentBranch === branch && [
    official, 'https://github.com/Riyoway/NotNow', 'git@github.com:Riyoway/NotNow.git'
  ].some(value => origin.toLowerCase() === value.toLowerCase())
  return { supported, current:head.slice(0,7) }
}

export function appInfo(directory = checkout, git = gitAt) {
  try { return sourceInfo(directory, git) }
  catch (error) { return { supported:false, detail:error.code || 'gitFailed' } }
}

export function checkAppUpdate(directory = checkout, git = gitAt, upstream = official) {
  const local = appInfo(directory,git)
  if (!local.supported) return { ...local, state:'unavailable', detail:local.detail || 'appUnsupported' }
  try {
    const head = git(directory, ['rev-parse','--verify','HEAD'])
    const transport = upstream === official ? httpsOnly : []
    const line = git(directory, [...transport,'ls-remote','--exit-code','--refs',upstream,branch])
    const [latest, ref] = line.split('\t')
    if (ref !== branch || !fullCommit.test(latest)) throw new UpdateError('gitFailed')
    const info = { ...local, current:head.slice(0,7), latest:latest.slice(0,7) }
    if (head === latest) return { ...info, state:'current' }
    if (git(directory,['status','--porcelain=v1','-uno','--ignore-submodules=none']))
      return { ...info, state:'blocked', detail:'dirtyCheckout' }
    let downloaded = true
    try { git(directory,['cat-file','-e',latest+'^{commit}']) }
    catch { downloaded = false }
    if (downloaded) {
      try { git(directory,['merge-base','--is-ancestor',head,latest]) }
      catch { return { ...info, state:'blocked', detail:'divergedCheckout' } }
    }
    return { ...info, state:'available' }
  } catch (error) {
    return { ...local, state:'unavailable', detail:error.code || 'gitFailed' }
  }
}

export function applyAppUpdate(directory = checkout, git = gitAt, upstream = official) {
  if (!sourceInfo(directory, git).supported) throw new UpdateError('appUnsupported')
  const trackedChanges = () => git(directory, ['status','--porcelain=v1','-uno','--ignore-submodules=none'])
  if (trackedChanges()) throw new UpdateError('dirtyCheckout')
  const before = git(directory, ['rev-parse','--verify','HEAD'])
  // Use a private ref so a concurrent fetch cannot change the commit selected for this update.
  const ref = 'refs/notnow/update-' + randomUUID()
  const transport = upstream === official ? httpsOnly : []
  try {
    git(directory, [...transport,'fetch','--no-tags','--no-recurse-submodules',
      '--no-write-fetch-head',upstream,branch + ':' + ref],35000)
    const fetched = git(directory, ['rev-parse','--verify',ref + '^{commit}'])
    if (!fullCommit.test(fetched)) throw new UpdateError('gitFailed')
    if (before === fetched) return { changed:false, current:fetched.slice(0,7) }

    try { git(directory, ['merge-base','--is-ancestor',before,fetched]) }
    catch { throw new UpdateError('divergedCheckout') }

    if (trackedChanges() || git(directory, ['rev-parse','--verify','HEAD']) !== before ||
        git(directory, ['symbolic-ref','--quiet','HEAD']) !== branch)
      throw new UpdateError('dirtyCheckout')
    // Git also guards conflicting untracked files. The extra flag protects ignored files.
    git(directory, ['merge','--ff-only','--no-edit','--no-overwrite-ignore',fetched])
    return { changed:true, current:fetched.slice(0,7) }
  } finally {
    git(directory, ['update-ref','-d',ref])
  }
}

export function updateApp() {
  return locked('updates', () => applyAppUpdate())
}

// The bytes come from one HTTPS URL on the project's official repository.
export async function downloadSkill(fetcher = fetch) {
  let response
  try {
    response = await fetcher(skillURL, {redirect:'error', signal:AbortSignal.timeout(20000)})
    if (!response.ok || !response.body) throw new Error()
    const chunks = []
    let bytes = 0
    for await (const chunk of response.body) {
      bytes += chunk.length
      if (bytes > maxSkillBytes) throw new Error()
      chunks.push(chunk)
    }
    const content = Buffer.concat(chunks)
    if (!/^---\r?\nname: notnow\r?\n/.test(content.toString('utf8')))
      throw new Error()
    return content
  } catch {
    throw new UpdateError('skillDownloadFailed')
  }
}
