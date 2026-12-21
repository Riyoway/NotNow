# Integrations and interoperability

Choose clients on the Windows **Agents** page. The installer records the absolute Node, script and state paths in hook commands and writes one Skill to each distinct target. Existing Skill directories are preserved. Inspect the files and review client trust after installation. Advanced command examples use the local runtime, as shown in the [README](../README.md#advanced-commands). If moving or replacing the checkout, uninstall first, then set up and install again.

## Adapter map

Paths below are relative to the user's home. A shared skill means `.agents/skills/notnow/SKILL.md`. The [skills CLI agent definitions](https://github.com/vercel-labs/skills/blob/main/src/agents/definitions.ts) identify shared and legacy directories.

| ID | User configuration or skill destination | Scope and caveats |
| --- | --- | --- |
| codex | `.codex/hooks.json` and shared skill | Honors CODEX_HOME for hooks. Trust both commands via /hooks. The Windows command uses PowerShell syntax tested with CLI 0.162.1. A different host shell can require a different launcher. |
| claude | `.claude/settings.json` and `.claude/skills` | Honors CLAUDE_CONFIG_DIR. Uses the command plus args exec form. Older releases may need updating. |
| gemini | `.gemini/settings.json` and shared skill | PowerShell command on Windows. Check hook enablement and host trust. [Runner source](https://github.com/google-gemini/gemini-cli/blob/main/packages/core/src/hooks/hookRunner.ts) |
| cursor | `.cursor/hooks.json` and shared skill | Cursor schema version 1 only. Other products and newer schema variants require separate validation. Verify command execution on your shell. |
| copilot | `.copilot/hooks/notnow.json` and `.copilot/skills` | Honors COPILOT_HOME. Requires CLI support for user hook files and exec with args. Other Copilot products may differ. |
| opencode | `.config/opencode/skills` | Advisory only |
| cline | `.cline/skills` | Advisory only. Enable skills as required by the installed release. |
| windsurf | Shared skill | Advisory only. For a legacy client that does not read the shared directory, copy the skill folder to the workspace's `.windsurf/skills/`. |
| roo | `.roo/skills` | Legacy or compatible fork only. The original extension was shut down. |
| universal | Shared skill | Explicit selection through the NotNow installer. |

See the hook references for [Codex](https://developers.openai.com/codex/hooks/), [Claude Code](https://code.claude.com/docs/en/hooks), [Gemini CLI](https://geminicli.com/docs/hooks/reference/), [Cursor](https://cursor.com/docs/agent/hooks) and [Copilot CLI](https://docs.github.com/en/copilot/reference/hooks-reference). A protocol test feeds documented JSON to the adapter. It cannot attest to loading, trust, timeouts or enforcement in an untested host build.

## Review strategy

Codex, Claude Code and Gemini CLI can receive additional model context on a later prompt. A prompt must match the original client, session and working directory. While the user initiates a turn, recent input alone does not silence conversational reminders. It still protects input and focus changes. Other active signals suppress the reminder. A reminder contains only controlled IDs, classes and statuses. Host rules and the model determine how it is presented.

Cursor, Copilot CLI, OpenCode, Cline, Windsurf, legacy Roo and generic skill readers use manual review. Ask in the current conversation, for example, “Check NotNow for deferred work in this task. If the desktop is clear, ask me which checks I want to resume.” If the original session is gone, review and cancel the stale item before authorizing new work in a new context. A client's native approval dialog may still appear independently.

## Windows and WSL

The npm package installs on Windows. The NotNow installer also supports a WSL session connected to a prepared Windows detector. Standalone Linux and macOS installations are blocked.

1. Use Windows Node to run `notnow setup`. Read the absolute home printed by setup. Keep it private and on a local Windows drive accessible from both environments.
2. In WSL, run the CLI directly from the same checkout with Linux Node. Set the shared directory before installation and for future CLI calls. This example uses the default Windows home of an account named Alex.

```sh
export NOTNOW_HOME=/mnt/c/Users/Alex/.notnow
node ./bin/notnow.js doctor
node ./bin/notnow.js install --agents "codex,claude"
```

3. Use the appropriate native installer in each environment. Windows and WSL have separate integration ledgers. WSL uses the Windows helper through executable interoperability. The queue and DND switch are shared. Approve and claim in the originating environment so paths and directory identities match. Run the same version on both sides. A binary/source mismatch needs Windows setup again.
4. Verify the doctor output reports `wsl` and a ready probe. Without the shared Windows probe the NotNow installer blocks registration. If interoperability fails after installation, the missing-signal policy still applies to activity checks.

## Removal and recovery

The one-command installer keeps the Windows app and the runtime entry point in a stable official Git checkout. A new checkout lives at `%USERPROFILE%\.notnow\app` by default. The installer reuses a valid existing checkout when it can. The GUI handles updates from that location.

Run `notnow uninstall` in each profile before removing the checkout. If you manually installed the global npm package earlier, remove it afterward with `npm uninstall --global notnow-agents`. Restart clients. Remove any externally installed Skill copy with its original tool. Review the list of preserved files. Modified groups or skills survive and may require manual removal. The shared data directory is retained. Delete it manually only after all profiles have been disconnected and outstanding items reviewed.

* The installer expects strict JSON and merges registered arrays only. Formatting may change. It rejects malformed files, duplicate keys, unsafe large numbers, linked configuration files and incompatible hook shapes. Avoid simultaneous external edits. A failure during a multi-file install can leave completed entries in place. Rerun or uninstall using the same profile.
* `NOTNOW_HOME` selects an absolute private data directory. `NOTNOW_AGENT_HOME` redirects integration writes to a test profile, suppressing PATH detection and host-specific directory overrides. Keep both paths stable. Do not point them at untrusted repositories or shared writable directories.
* If a process was killed during an update, inspect `doctor`. After confirming all NotNow processes in both environments have exited, remove only the abandoned empty `state.lock` or `install.lock` directory. Restore damaged JSON from a known-good copy. Hooks can return an error denial when state cannot be read. Host failures and timeouts may still allow operations.
