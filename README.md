<p align="center">
  <img src="assets/notnow.gif" width="144" height="144" alt="NotNow — a raised hand with a blinking pause symbol">
</p>

<h1 align="center">NotNow</h1>

<p align="center"><strong>English</strong> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <a href="README.zh-CN.md">简体中文</a></p>

<p align="center"><strong>AI agents should know when to leave you alone.</strong></p>

NotNow is a local CLI, a set of pre-tool hooks and an English [Agent Skill](skills/notnow/SKILL.md). It lets an agent keep editing code or running small tests while deferring a visible browser, keyboard input, a desktop screenshot or a heavy build.

For example, during a fullscreen game, a supported hook can deny a headed Playwright test, save a reviewable operation and suggest a headless run. Closing the game never executes the postponed test. You decide whether to return to it.

**Windows** · [MIT](LICENSE) · No runtime npm dependencies · No telemetry or background service

## Quick start on Windows

Use a trusted local checkout, x64 Windows 10/11 with .NET Framework 4.8 and Windows Runtime metadata, and Node.js 20.10 or newer. Node 22 was tested. The compiler ships with supported Windows installations. No global installation is necessary to inspect the CLI.

```powershell
git clone https://github.com/Riyoway/NotNow.git
cd NotNow
node .\bin\notnow.js help
node .\bin\notnow.js doctor
```

To put the executable on your PATH, run the following from this directory with a user-writable npm prefix. Keep this checkout in place while the hooks refer to it. This is an unpublished local package.

```powershell
npm install --global .
notnow setup
notnow install --agents "codex,claude"
notnow doctor
```

* `setup` compiles the Windows probe locally and writes a starter configuration if absent. Windows `install` also prepares a missing probe. No administrator rights are needed for the integrations.
* Omit `--agents` to select all detected clients. Inspect `doctor` beforehand. Detection uses profile directories and command names on PATH. Stale directories may remain after a client is removed.
* Restart clients. In Codex, open `/hooks`, inspect the two commands and trust them if appropriate. Review the hooks in Claude Code and approve any required settings prompts. Hooks depend on local client support, trust and permissions. A configured file alone cannot prove a hook ran.
* For a safe smoke test, turn on `notnow dnd on --for 5m` and ask the agent to run only the harmless shell command `echo notnow-test --headed`. The flag triggers the visible-browser recognizer. Check `notnow pending` for its ID, use `notnow cancel ID`, then `notnow dnd off`. Never use an actual disruptive command to test a new integration.
* Without a global npm installation, substitute `node <absolute-path-to-bin/notnow.js>` for `notnow`. The skill expects the executable on PATH. Do not use an unverified registry package named `notnow`.

### Windows tray and settings

Run `notnow gui` to open settings and add the NotNow icon beside the Windows clock. For the icon alone, run `notnow tray`. Windows may put the icon in the hidden icons menu. Left-click to open settings. Closing the window releases the interface and leaves the tray icon available for this session. Right-click to quit or run `notnow tray stop` before updating or uninstalling. With the default Windows desktop setup, exiting the tray pauses protection until it starts again.

After `notnow install`, the Windows GUI opens, a NotNow desktop shortcut is created, and the tray is registered to start at sign-in. The **Settings** gear controls those behaviors and whether protection pauses when the tray closes. Use `--no-launch` to skip opening this time or `--no-desktop` for an integrations-only install.

Open **Updates** to check the app and managed Skills against GitHub. Update actions appear only when there is something to apply. The app rebuilds and reopens after a successful update. **Update Skills** refreshes NotNow-managed copies from GitHub and preserves locally edited copies. Skills installed through a separate manager remain that manager's responsibility.

In **Processes → Running processes**, choose **Add game** or **Exclude** to save a rule immediately. Added processes appear in **Games** by executable name.

Use **Test detection** or `notnow overlay` to show live detection without taking focus or writing detection history. The same button or `notnow overlay stop` closes it.

* The sidebar controls protection, detection mode and language. Settings are saved locally. The interface supports English, Japanese, Korean and Simplified Chinese.
* **Games** lists local Steam and Epic installations. Toggle individual titles or select and clear all matches in the current search. Missing icons fall back to an initial.
* **Processes** accepts a process name, an .exe file or a running app from the current Windows session. The picker shows app icons when available and supports searching by app or exe name. A rule applies to every executable with that base name. Exclusions and disabled titles suppress foreground triggers. Manual DND, media, microphone, recent input and load rules still apply where enabled.
* **Recent activity** shows the latest 50 deferred operations. You can hold an item or approve one fresh retry after protection clears. Use Refresh to reload external changes.

The first launch builds the desktop helper locally. The Windows tray waits for clicks. Activity checks run on demand.

### Hosts

| Client | Tool gate | Review in conversation |
| --- | --- | --- |
| Codex CLI, Claude Code | PreToolUse denial, tested with real local CLIs and synthetic model replies | UserPromptSubmit context |
| Gemini CLI | BeforeTool denial, protocol tested | BeforeAgent context |
| Cursor version 1 hooks | preToolUse denial, protocol tested | Manual |
| GitHub Copilot CLI | preToolUse denial, protocol tested | Manual |
| OpenCode, Cline, Windsurf, legacy Roo Code and other skill readers | Advisory skill only | Manual |

No guarantee extends to clients that skip hooks, to every editor extension or to desktop applications from the same vendor. See [integration details](docs/integrations.md) for exact locations, fallback steps and the WSL setup.

### Install the Windows Skill

After installing the NotNow CLI on Windows, run this command to install the shared Skill without agent-specific hooks.

```powershell
notnow install --agents universal
```

The npm installer blocks other OS targets. The Skill is hidden from default third-party discovery so users go through NotNow’s platform check. Windows users can also connect a WSL session to the [Windows detector](docs/integrations.md#windows-and-wsl).

## Game and fullscreen protection

After updating, run `notnow setup` on Windows to rebuild the detector. Run `notnow games` to count Steam and Epic install folders without listing titles. Choose one mode and check it with `notnow status`.

| Command | Start automatic protection when… |
| --- | --- |
| `notnow mode game` | A recognized game is in the foreground, including windowed games |
| `notnow mode fullscreen` | A foreground app fills the monitor, including borderless apps |
| `notnow mode game-or-fullscreen` | Either condition holds |
| `notnow mode game-pointer` | A recognized game is in the foreground **and** the pointer is over that window |
| `notnow mode game-running` | A registered executable or a recognized Steam or Epic game is running in this session, including when minimized |
| `notnow mode all` | Use all default signals, including running games, media, calls and recent input |

The mode persists. Manual DND, missing-signal safeguards and the default 30-second cooldown still apply. A launcher may include non-game software. Add unrecognized executable names to `games` or set `autoGames` to false for manual matching.

## Everyday controls

Terminal commands show short summaries. Use `notnow doctor --json` for full details. Pipes and redirects default to JSON. Use `--text` to keep the summary. Hooks always return JSON. Use `--no-color` or set `NO_COLOR=1` to disable terminal colors.

| Command | Effect |
| --- | --- |
| `notnow status` | Sample activity, show reasons, missing signals, CPU/GPU, idle and cooldowns |
| `notnow check browser --json` | Get a JSON allow/defer decision and a suggested alternative, with no new queue entry |
| `notnow dnd on --reason streaming --for 2h` | Protect the desktop explicitly. Omit the duration for indefinite protection |
| `notnow dnd off` | Clear the manual override. Other signals still apply |
| `notnow disable` / `notnow enable` | Bypass or restore the tool gate. Disabling also bypasses pending hook restrictions |
| `notnow pending` / `notnow pending --all` | Review outstanding work or include closed items |
| `notnow config` | Show the configuration path and effective options |
| `notnow doctor` | Inspect profile detection, hook registrations, probe readiness and errors |
| `notnow uninstall` | Remove managed integrations in the current profile, preserving edits, shared state and preferences |

Use `manual`, `game`, `meeting`, `video`, `sharing` or `streaming` as DND reasons. Duration suffixes are `s`, `m`, `h` and `d`. A JSON `defer` decision is a successful check with exit status zero. Inspect the decision field. CLI errors return nonzero.

## Return to a postponed operation

Replace `ID` with the identifier shown by `pending`. The following choices are alternatives.

| Choice | Command | Behavior |
| --- | --- | --- |
| Immediately | `notnow resume ID --now` | Explicitly override protection for one matching retry within 60 seconds |
| When clear | `notnow resume ID --after` or `notnow resume ID` | Wait up to 24 hours for observed clearance, then permit a matching retry for 30 minutes by default |
| Later | `notnow resume ID --in 30m` | Begin a 30-minute approval window in half an hour. Activity checks still apply |
| Indefinitely | `notnow hold ID` | Keep the item without reminders. Use `notnow remind ID` to restore pending review |
| Skip or cancel | `notnow skip ID` or `notnow cancel ID` | Close the item and suppress matching retries for that task |

For hook records, return to the original agent, session and directory. Review the intended step, current permissions and task context, then request a fresh matching call. Changed arguments or a new session do not inherit approval. If the call succeeds, run `notnow done ID`. An issued record means the gate released the request. Host policy can still deny it. Use `hold` after failure and review before approving another attempt.

For advisory clients, record a **short non-sensitive intent** in the project directory. Reuse the same agent and task labels when claiming it. For example, the sequence below is split across a deferral, a later user decision and a fresh check.

```sh
notnow defer browser --agent opencode --task checkout --intent "Review interactive checkout"
notnow pending
notnow resume ID --after
notnow claim ID --agent opencode --task checkout
```

Only after an allow decision should the agent perform the reviewed operation and mark it done. Add `--depends ID,ID` to defer until prerequisite items are done. A manual claim does not override a native gate. Use the hook's existing record if available.

**No replay or timer execution.** NotNow never stores executable jobs, wakes an agent, sends a popup or replays a shell command. It can add a reminder to a later user turn. On clients without that facility, ask the agent to check pending work the next time you speak. Claims and approvals rely on cooperating agents and the local user's authority. They are not a separate authentication system.

## What it can miss

Detection runs on demand. A window switch between samples can be missed. Media can include music, microphone activity can include recording, and a fullscreen app may be unrelated to gaming. Muted calls, shares and streams can go undetected. Use explicit DND for important sessions. This does not toggle or mirror Windows Do Not Disturb.

The classifier recognizes common tool names and shell patterns. Opaque scripts, nested automation, indirect launches, already-running jobs and host UI changes can escape it. Headless defaults can be changed by project configuration. Verify the actual test configuration. A hook neither controls arbitrary desktop software nor throttles running processes.

## Further reading

* [Architecture, privacy and configuration](docs/architecture.md)
* [Agent installation, interoperability and removal](docs/integrations.md)
* [Validation and measured overhead](docs/testing.md)
* [MIT license](LICENSE)

**Don't stop working. Just stop interrupting.**
