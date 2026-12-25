import { context, intent } from './queue.js'
import { assess } from './classify.js'

const nestedDeny = reason => ({ hookSpecificOutput: {
  hookEventName: 'PreToolUse', permissionDecision: 'deny', permissionDecisionReason: reason
} })
const nestedPrompt = additionalContext => ({ hookSpecificOutput: {
  hookEventName: 'UserPromptSubmit', additionalContext
} })

const common = { event: 'PreToolUse', prompt: 'UserPromptSubmit', deny: nestedDeny, inject: nestedPrompt }
export const adapters = {
  codex: { ...common, directory: '.codex', env: 'CODEX_HOME', settings: 'hooks.json', shared: true },
  claude: { ...common, directory: '.claude', env: 'CLAUDE_CONFIG_DIR', settings: 'settings.json', exec: true },
  gemini: {
    directory: '.gemini', settings: 'settings.json', shared: true,
    event: 'BeforeTool', prompt: 'BeforeAgent',
    deny: reason => ({ decision: 'deny', reason }),
    inject: additionalContext => ({ hookSpecificOutput: { hookEventName: 'BeforeAgent', additionalContext } })
  },
  cursor: {
    directory: '.cursor', settings: 'hooks.json', event: 'preToolUse', shared: true, version: 1,
    deny: agent_message => ({ permission: 'deny', agent_message }), pass: { permission: 'allow' }
  },
  copilot: {
    directory: '.copilot', env: 'COPILOT_HOME', settings: 'hooks/notnow.json', event: 'preToolUse', version: 1,
    deny: permissionDecisionReason => ({ permissionDecision: 'deny', permissionDecisionReason })
  },
  opencode: { directory: '.config/opencode' },
  windsurf: { directory: '.codeium/windsurf', shared: true },
  cline: { directory: '.cline' },
  roo: { directory: '.roo' },
  universal: { directory: '.agents', shared: true }
}

export function normalize(agent, event, payload, cfg) {
  const spec = adapters[agent]
  if (!spec?.event || ![spec.event, spec.prompt].includes(event) || !payload || typeof payload !== 'object')
    throw Error('Invalid hook or payload.')
  const session = payload.session_id || payload.sessionId || payload.conversation_id
  const ctx = context(agent, session, payload.cwd || payload.workspace_roots?.[0] || process.cwd())
  if (event === spec.prompt) return { ctx, prompt: true }
  const tool = payload.tool_name ?? payload.toolName
  if (!tool || typeof tool !== 'string') throw Error('Missing tool name.')
  let args = payload.tool_input ?? payload.toolArgs ?? {}
  if (typeof args === 'string' && agent === 'copilot') {
    try { args = JSON.parse(args) } catch { /* Older clients can send a literal command. */ }
  }
  const { kind, alternative } = assess(tool, args, cfg, ctx.cwd)
  // A pass needs no fingerprint. Avoid sorting and hashing entire file edits.
  const quiet = (kind === 'safe' || kind === 'headless') && (cfg.policy[kind] ?? 'allow') === 'allow'
  return { ctx, alternative, quiet, request: quiet ? {kind} : intent(ctx, kind, tool, args) }
}

export function denial(result) {
  return 'NotNow deferred ' + result.kind + ' (' + result.id + ', ' + result.why + '). ' +
    result.alternative + ' Continue independent work. Do not retry or change protection. ' +
    'Review with the user in chat when clear. Run notnow pending for details.'
}
