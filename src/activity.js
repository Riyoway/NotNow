import { signals } from './config.js'

// Keep only release deadlines. Never persist a sample or the active application.
export function activity(state, raw, cfg, now, pressure = false) {
  const ignored = new Set(cfg.ignoreSignals)
  const observed = new Set()
  const missing = []
  const mark = (key, value) => {
    if (!ignored.has(key) && value) observed.add(key)
  }
  const idle = Number.isFinite(raw.idleMs)
  if (!idle) missing.push('input')
  if (!Number.isInteger(raw.shell)) missing.push('shell')
  for (const key of ['fullscreen', 'game', 'meeting', 'broadcast', 'media', 'microphone']) {
    if (typeof raw[key] !== 'boolean') missing.push(key)
    mark(key, raw[key] === true)
  }
  mark('game', raw.shell === 3)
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
  if (cfg.unknown === 'protect' && (raw.unavailable || !idle || (missing.includes('fullscreen') && missing.includes('shell'))))
    reasons.push('unknown')
  return {
    enabled: state.enabled, dnd: state.dnd, reasons, cooling, missing,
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
