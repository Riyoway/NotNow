import { signals } from './config.js'

// Keep only release deadlines. Never persist a sample or the active application.
export function activity(state, raw, cfg, now, pressure = false) {
  if (cfg.requireTray && raw.trayReady === false) {
    state.until = {}
    return {enabled:false, protected:false, pausedByTray:true, mode:cfg.mode,
      reasons:[], cooling:[], missing:[], dnd:state.dnd, idle:null, cpu:null, gpu:null}
  }
  const ignored = new Set(cfg.ignoreSignals)
  if (raw.excluded) {
    for (const key of ['game', 'fullscreen', 'meeting', 'broadcast', 'busy', 'presentation']) ignored.add(key)
  }
  const mode = cfg.mode
  const pointer = mode === 'game-pointer'
  const running = mode === 'game-running'
  const full = mode === 'fullscreen' || mode === 'game-or-fullscreen'
  if (mode !== 'all') {
    for (const key of signals) {
      if (key === 'game' && mode !== 'fullscreen' && !running) continue
      if (key === 'runningGame' && running) continue
      if (key === 'fullscreen' && full) continue
      ignored.add(key)
    }
  }
  if ((state.lastMode ?? 'all') !== mode) state.until = {}
  state.lastMode = mode
  const observed = new Set()
  const missing = []
  const mark = (key, value) => {
    if (!ignored.has(key) && value) observed.add(key)
  }
  const idle = Number.isFinite(raw.idleMs)
  if (!idle) missing.push('input')
  if (!Number.isInteger(raw.shell)) missing.push('shell')
  for (const key of ['fullscreen', 'game', 'meeting', 'broadcast', 'media', 'microphone']) {
    if (ignored.has(key)) continue
    if (typeof raw[key] !== 'boolean') missing.push(key)
    mark(key, raw[key] === true && (key !== 'game' || !pointer || raw.pointerInside === true))
  }
  if (!ignored.has('runningGame')) {
    if (typeof raw.runningGame !== 'boolean') missing.push('runningGame')
    mark('runningGame', raw.runningGame === true)
  }
  if (mode === 'all') mark('game', raw.shell === 3)
  if (full) mark('fullscreen', raw.shell === 3)
  if (pointer && raw.game && typeof raw.pointerInside !== 'boolean') missing.push('pointerInside')
  if (raw.gamePathUnavailable && !running) missing.push('gamePath')
  mark('presentation', raw.shell === 4)
  mark('busy', [1, 2, 6, 7].includes(raw.shell))
  mark('recent', idle && raw.idleMs < cfg.recentSeconds * 1000)
  for (const key of ['cpu', 'gpu']) {
    if (!pressure) continue
    if (!Number.isFinite(raw[key])) { missing.push(key); continue }
    const margin = state.until[key] > now ? cfg.releaseMargin : 0
    mark(key, raw[key] >= cfg[key + 'Threshold'] - margin)
  }
  for (const key of signals) {
    if (ignored.has(key) || state.until[key] <= now) delete state.until[key]
    // Recent input already has its own rolling timeout.
    if (observed.has(key) && key !== 'recent' && cfg.cooldownSeconds > 0)
      state.until[key] = now + cfg.cooldownSeconds * 1000
  }
  if (state.dnd?.until && state.dnd.until <= now) state.dnd = null
  const cooling = signals.filter(key => state.until[key] > now && !observed.has(key))
  const reasons = [...observed, ...cooling]
  if (state.dnd) reasons.unshift('dnd')
  const insufficient = missing.includes('runningGame') || (mode === 'all'
    ? !idle || (typeof raw.fullscreen !== 'boolean' && !Number.isInteger(raw.shell))
    : missing.some(key => ['game','gamePath','pointerInside','fullscreen'].includes(key)))
  if (cfg.unknown === 'protect' && (raw.unavailable || insufficient))
    reasons.push('unknown')
  return {
    enabled: state.enabled, mode, dnd: state.dnd, reasons, cooling, missing,
    pointerInside: pointer ? raw.pointerInside ?? null : undefined,
    protected: state.enabled && reasons.length > 0,
    idle: idle ? raw.idleMs >= cfg.idleSeconds * 1000 : null,
    cpu: raw.cpu ?? null, gpu: raw.gpu ?? null, unavailable: raw.unavailable
  }
}

export function policy(kind, status, cfg) {
  if (!status.enabled) return []
  const rule = cfg.policy[kind] || (['safe', 'headless'].includes(kind) ? 'allow' : 'protect')
  if (rule === 'allow') return []
  if (rule === 'always') return ['policy']
  return status.reasons.filter(reason => kind === 'heavy' ? reason !== 'recent' : !['cpu','gpu'].includes(reason))
}
