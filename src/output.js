// Interactive summaries only. Keep protocol payloads and piped data intact.
const list = values => values.join(', ') || 'none'
const when = value => new Date(value).toLocaleString()
const reasonNames = {
  recent: 'recent input', microphone: 'microphone in use', media: 'media playing',
  dnd: 'manual DND', cpu: 'high CPU', gpu: 'high GPU', unknown: 'activity unknown'
}
function reasons(keys = []) {
  return list(keys.map(k => Object.hasOwn(reasonNames, k) ? reasonNames[k] : k))
}

function status(s) {
  if (!s) return []
  const state = !s.enabled ? 'Off' : s.protected ? 'Protected' : 'Clear'
  const lines = ['Protection  ' + state + '  (mode: ' + s.mode + ')']
  if (s.protected) lines.push('Reasons     ' + reasons(s.reasons))
  if (s.dnd) lines.push('DND         ' + dnd(s.dnd))
  if (s.cooling.length) lines.push('Cooldown    ' + reasons(s.cooling))
  if (s.pointerInside != null) lines.push('Pointer     ' + (s.pointerInside ? 'inside' : 'outside') + ' foreground window')
  const load = [s.cpu != null && 'CPU ' + s.cpu + '%', s.gpu != null && 'GPU ' + s.gpu + '%',
    s.idle != null && (s.idle ? 'idle' : 'active')].filter(Boolean)
  if (load.length) lines.push('System      ' + load.join('  ·  '))
  if (s.unavailable || s.missing.length) lines.push('Unavailable ' + (s.unavailable || list(s.missing)))
  return lines
}

function dnd(value) {
  if (!value) return 'off'
  return value.reason + (value.until ? ' until ' + when(value.until) : ' until turned off')
}

function doctor(r) {
  const lines = ['NotNow  ·  ' + r.platform + '  ·  ' + (r.probe === 'ready' ? 'probe ready' : 'probe: ' + (r.probe || 'unknown')),
    ...status(r.status)]
  const agents = r.agents || []
  const managed = agents.filter(a => !['absent','advisory only'].includes(a.hook))
  const others = agents.filter(a => a.detected && !managed.includes(a))
  lines.push('')
  if (!managed.length) lines.push('No NotNow hooks configured.')
  for (const a of managed)
    lines.push(a.agent.padEnd(12) + 'Hook ' + a.hook + '  ·  Skill ' + (a.skill ? 'present' : 'missing'))
  if (others.length) lines.push('Detected without hooks: ' + list(others.map(a => a.agent)))
  if (managed.length) lines.push('Check hook trust in each client.' +
    (managed.some(a => a.agent === 'codex') ? ' In Codex, open /hooks.' : ''))
  if (r.issues.length) lines.push('', ...r.issues.map(msg => 'Warning: ' + msg))
  return lines
}

function record(r) {
  const lines = [r.id + '  ' + r.status + '  ' + r.agent + '  ' + r.intent]
  if (r.reasons?.length) lines.push('  Reason: ' + reasons(r.reasons))
  if (r.dependencies?.length) lines.push('  Depends on: ' + list(r.dependencies))
  if (r.approval) {
    const a = r.approval
    const start = a.immediate ? 'Immediate override' : a.from == null ? 'Waiting for clearance' : 'From ' + when(a.from)
    lines.push('  ' + start + ' · expires ' + when(a.expires) + ' · no automatic execution')
  }
  return lines
}

export function summaryLines(command, r) {
  const preserved = (r.preserved || []).map(p => 'Preserved: ' + p)
  switch (command) {
    case 'doctor': return doctor(r)
    case 'status': return status(r)
    case 'setup': return ['Windows probe: ' + r.probe, 'Home: ' + r.home]
    case 'install': return [
      'Agents: ' + list(r.agents) + '  ·  ' + (r.added.length ? r.added.length + ' files updated' : 'no changes'),
      ...(r.probe === 'ready' ? [] : ['Probe: ' + r.probe]), ...preserved,
      'Restart clients and review their hooks.' + (r.agents.includes('codex') ? ' In Codex, open /hooks.' : '')
    ]
    case 'uninstall': return ['Removed NotNow entries from ' + r.removed.length + ' files.',
      ...preserved, 'Kept settings and pending work in ' + r.retained, 'Restart affected clients.']
    case 'games': return r.unavailable ? ['Probe: ' + r.unavailable] :
      ['Steam ' + r.steam + '  ·  Epic ' + r.epic + '  ·  Auto-detection ' + (r.autoGames ? 'on' : 'off')]
    case 'mode': return ['Protection mode: ' + r.mode]
    case 'enable': case 'disable': return ['Protection ' + (r.enabled ? 'enabled' : 'disabled')]
    case 'dnd': return ['Manual DND: ' + dnd(r.dnd) + (r.enabled ? '' : ' (protection disabled)')]
    case 'pending': return r.length ? r.flatMap(record) : ['No matching operations.']
    case 'config': return [r.path, ...Object.entries(r.settings).map(([key,value]) => {
      const text = Array.isArray(value) ? list(value) : typeof value === 'object' ?
        list(Object.entries(value).map(([k,v]) => k + '=' + v)) : String(value)
      return key.padEnd(20) + text
    })]
    case 'check': case 'claim': case 'defer': {
      const fields = [r.decision.toUpperCase(), r.kind, r.id, r.why, r.reasons?.length && reasons(r.reasons)]
      return [fields.filter(Boolean).join('  ·  '), r.alternative].filter(Boolean)
    }
    default: return record(r)
  }
}

export function outputOptions(argv, terminal) {
  const args = [...argv]
  let json = !terminal
  for (const index of [0, -1]) {
    const flag = args.at(index)
    if (flag === '--json' || flag === '--text') {
      json = flag === '--json'
      args.splice(index,1)
    }
  }
  return {args, json}
}
