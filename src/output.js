// Only the human-readable renderer emits terminal styles.
const list = values => values.join(', ') || 'none'
const when = value => new Date(value).toLocaleString()
const clean = text => String(text).replace(/[\x00-\x1f\x7f-\x9f]/g, '')
const reasonNames = {
  runningGame: 'game running',
  recent: 'recent input', microphone: 'microphone in use', media: 'media playing',
  dnd: 'manual DND', cpu: 'high CPU', gpu: 'high GPU', unknown: 'activity unknown'
}
const agentNames = { codex:'Codex', claude:'Claude Code', copilot:'Copilot CLI', gemini:'Gemini CLI',
  cursor:'Cursor', windsurf:'Windsurf', opencode:'OpenCode', cline:'Cline', roo:'Roo Code', universal:'Universal' }
const agentName = id => Object.hasOwn(agentNames,id) ? agentNames[id] : clean(id)
const reason = k => Object.hasOwn(reasonNames, k) ? reasonNames[k] : clean(k)
const reasons = keys => list(keys.map(reason))

export function useColor(tty, env = process.env) {
  return Boolean(tty && !env.NO_COLOR && env.TERM !== 'dumb' && env.FORCE_COLOR !== '0')
}

function palette(color) {
  const paint = code => value => color ? '\x1b[' + code + 'm' + clean(value) + '\x1b[0m' : clean(value)
  return {brand:paint('1;97;41'), bold:paint(1), dim:paint(90), cyan:paint('1;96'),
    green:paint('1;92'), yellow:paint('1;93'), red:paint('1;91')}
}

export function errorText(message, color) {
  return palette(color).red('× NotNow') + '  ' + clean(message)
}

function dnd(value) {
  if (!value) return 'off'
  return value.reason + (value.until ? ' until ' + when(value.until) : ' until turned off')
}

export function summaryLines(command, r, { color=false, columns=80 } = {}) {
  const {brand,bold,dim,cyan,green,yellow,red} = palette(color)
  const lines = []
  const rail = dim('│')
  const ok = green('✓')
  const warn = yellow('!')
  const next = msg => lines.push(...(dim('└') + '  ' + msg).split('\n'))
  const row = (label,value) => lines.push(rail + '  ' + label.padEnd(12) + value)
  const section = title => lines.push(rail, cyan('◇') + '  ' + bold(title))
  const heading = title => lines.push('',dim('┌') + '  ' + brand(' NotNow ') + '  ' + bold(title))
  const note = msg => lines.push(warn + '  ' + clean(msg))
  const field = (key,value) => dim(key) + ' ' + bold(value)
  const sep = dim('  ·  ')
  const probe = value => value === 'ready' ? green('Probe ready') : yellow('Probe: ' + (value || 'unknown'))
  const details = (label,items) => {
    let part = ''
    for (const item of items) {
      if (part && part.length + item.length + 2 > columns-16) {
        row(label,part)
        label = ''
        part = ''
      }
      part += (part ? ', ' : '') + clean(item)
    }
    if (part) row(label,part)
  }

  function status(s) {
    if (!s) return
    const state = s.pausedByTray ? yellow('○ Paused · tray closed') :
      !s.enabled ? red('○ Disabled') : s.protected ? yellow('● Protected') : green('● Clear')
    if (columns < 58) {
      row('Protection',state)
      row('Mode',bold(s.mode))
    } else row('Protection',state + sep + field('Mode',s.mode))
    if (s.protected) details('Reasons',s.reasons.map(reason))
    if (s.dnd) row('DND',yellow(dnd(s.dnd)))
    if (s.cooling.length) row('Cooldown',reasons(s.cooling))
    if (s.pointerInside != null) row('Pointer',(s.pointerInside ? 'Inside' : 'Outside') + ' foreground window')
    const load = ['cpu','gpu'].filter(k=>s[k]!=null).map(k=>
      dim(k.toUpperCase()) + ' ' + (s.reasons.includes(k) ? yellow : bold)(s[k]+'%'))
    if (s.idle != null && columns >= 54) load.push(s.idle ? 'Idle' : 'Active')
    if (load.length) row('System',load.join(sep))
    if (s.unavailable || s.missing.length) row('Unavailable',yellow(s.unavailable || list(s.missing)))
  }

  function doctor() {
    heading('Diagnostics')
    row('Platform',clean(r.platform === 'windows' ? 'Windows' : r.platform) + sep + probe(r.probe))
    status(r.status)
    section('Agents')
    const agents = r.agents || []
    const managed = agents.filter(a => !['absent','advisory only'].includes(a.hook))
    for (const a of managed) {
      const hook = a.hook === 'configured' ? green('✓ Hook configured') : red('× Hook '+a.hook)
      const skill = a.skill ? green('✓ Skill present') : yellow('! Skill missing')
      if (columns < 54) {
        row(agentName(a.agent),hook)
        row('',skill)
      } else row(agentName(a.agent),hook + sep + skill)
    }
    if (!managed.length) lines.push(rail + '  No NotNow hooks configured.')
    const others = agents.filter(a => a.detected && !managed.includes(a))
    details('No hooks',others.map(a => agentName(a.agent)))
    for (const msg of r.issues) note(msg)
    if (managed.some(a=>a.agent === 'codex' && a.hook === 'configured'))
      next('Review hook trust in each client.' + (columns < 60 ? '\n   ' : ' ') + 'In Codex, open ' + cyan('/hooks') + '.')
    else if (managed.length) next('Review hook settings and trust in each client.')
    else next('See ' + cyan('notnow help') + ' for setup options.')
  }

  function record(item) {
    const paint = ['approved','done','issued'].includes(item.status) ? green : yellow
    lines.push(cyan(item.id) + '  ' + paint(item.status) + '  ' + bold(agentName(item.agent)) + '  ' + clean(item.intent))
    if (item.reasons?.length) row('Reason',reasons(item.reasons))
    if (item.dependencies?.length) row('Depends on',clean(list(item.dependencies)))
    if (item.approval) {
      const a = item.approval
      row('Approval',a.immediate ? yellow('Immediate override') : a.from == null ? 'Waiting for clearance' : 'From ' + when(a.from))
      row('Expires',when(a.expires) + sep + 'No automatic execution')
    }
  }

  switch (command) {
    case 'gui': case 'tray': case 'overlay':
      return [cyan('NotNow') + '  ' + ({gui:'Opening Windows controls', tray:'Starting the tray icon',
        stop:'Closing Windows controls', overlay:'Starting the detection overlay',
        'overlay-stop':'Closing the detection overlay'})[r.action]]
    case 'help': case '-h': case '--help':
      return r.split('\n').map((line,i) => i === 0 ? brand(' NotNow ') + '  ' + bold(line.replace(/^NotNow\s+\|\s+/,'')) :
        clean(line).replace(/^  notnow (\S+)/,(_,name) => '  ' + dim('notnow') + ' ' + cyan(name)))
    case 'doctor': doctor(); break
    case 'status': heading('Status'); status(r); next(cyan('notnow pending') + ' to review deferred work.'); break
    case 'setup':
      lines.push('',brand(' NotNow ') + '  ' + probe(r.probe),dim('└') + '  ' + clean(r.home))
      break
    case 'bootstrap': case 'setup-desktop': case 'install':
      if (!r.agentPicker) {
        lines.push(cyan('◇') + '  ' + bold(list(r.agents.map(agentName))) + sep +
          (r.added.length ? green(r.added.length + ' files updated') : dim('No changes')))
        if (r.probe !== 'ready') lines.push(probe(r.probe))
        if (!r.agents.length) note(r.next)
        for (const path of r.preserved) note('Preserved: ' + path)
      }
      if (r.checkout) row('Checkout',clean(r.checkout))
      if (r.desktop) {
        row('Windows',field('Startup',r.desktop.startup?'on':'off') + sep +
          field('Desktop shortcut',r.desktop.shortcut?'on':'off'))
        if (r.desktop.opened) row('GUI',green('Opened'))
        for (const warning of r.desktop.warnings) note(warning)
      }
      if (r.agentPicker) next('Choose your agents in the NotNow window.')
      else if (r.added.length) next('Restart clients and review their hooks.' +
        (r.agents.includes('codex') ? ' In Codex, open ' + cyan('/hooks') + '.' : ''))
      break
    case 'uninstall':
      lines.push(ok + '  Removed NotNow entries from ' + bold(r.removed.length) + ' files.')
      for (const path of r.preserved) note('Preserved: ' + path)
      if (r.warning) note(r.warning)
      row('Kept data',clean(r.retained))
      next('Restart affected clients.')
      break
    case 'games':
      if (r.unavailable) note('Probe: ' + r.unavailable)
      else lines.push(field('Steam',r.steam) + sep + field('Epic',r.epic) + sep +
        'Auto-detection ' + (r.autoGames ? green('on') : yellow('off')))
      break
    case 'mode': lines.push(ok + '  Protection mode: ' + cyan(r.mode)); break
    case 'enable': case 'disable':
      lines.push(r.enabled ? green('✓ Protection enabled') : yellow('○ Protection disabled'))
      break
    case 'dnd':
      lines.push('Manual DND: ' + (r.dnd ? yellow : bold)(dnd(r.dnd)) + (r.enabled ? '' : red(' (protection disabled)')))
      break
    case 'pending':
      if (r.length) r.forEach(record)
      else lines.push(ok + '  No matching operations.')
      break
    case 'config':
      lines.push(cyan(r.path))
      for (const [key,value] of Object.entries(r.settings)) {
        const text = Array.isArray(value) ? list(value) : typeof value === 'object' ?
          list(Object.entries(value).map(([k,v]) => k + '=' + v)) : String(value)
        lines.push(clean(key).padEnd(20) + bold(text))
      }
      break
    case 'check': case 'claim': case 'defer': {
      const paint = r.decision === 'allow' ? green : yellow
      lines.push([paint(r.decision.toUpperCase()), ...[r.kind,r.id,r.why].filter(Boolean).map(clean)].join(sep))
      if (r.reasons?.length) row('Reason',reasons(r.reasons))
      if (r.alternative) next(clean(r.alternative))
      break
    }
    default: record(r)
  }
  return lines
}

export function outputOptions(argv, terminal) {
  const args = [...argv]
  let json = !terminal
  let noColor = false
  while (args.length) {
    const flags = ['--json','--text','--no-color']
    const index = flags.includes(args[0]) ? 0 : -1
    const flag = args.at(index)
    if (!flags.includes(flag)) break
    if (flag === '--no-color') noColor = true
    if (flag === '--json' || flag === '--text') {
      json = flag === '--json'
    }
    args.splice(index,1)
  }
  return {args, json, noColor}
}
