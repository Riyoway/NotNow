<p align="center">
  <img src="assets/notnow.gif" width="144" height="144" alt="NotNow — a raised hand with a blinking pause symbol">
</p>

<h1 align="center">NotNow</h1>

<p align="center"><strong>English</strong> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <a href="README.zh-CN.md">简体中文</a></p>

<p align="center"><strong>AI agents should know when to leave you alone.</strong></p>

NotNow is a Windows tray app with pre-tool hooks and an English [Agent Skill](skills/notnow/SKILL.md). It lets an agent keep editing code or running small tests while deferring a visible browser, keyboard input, a desktop screenshot or a heavy build.

For example, during a fullscreen game, a supported hook can deny a headed Playwright test, save a reviewable operation and suggest a headless run. Closing the game never executes the postponed test. You decide whether to return to it.

**Windows** · [MIT](LICENSE) · No runtime npm dependencies · No telemetry or background service

## Quick start on Windows

Install with one command in PowerShell. Requires x64 Windows 10 or 11 with .NET Framework 4.8, Node.js 20.10 or later, and Git for Windows.

```powershell
npx -y github:Riyoway/NotNow
```

The installer opens **Agents** after preparing the app. Check the clients you want and click **Install selected**. Use **Select detected** to check clients found on your PC. You can return to this page anytime to add another client.

Restart the selected clients. In Codex, open `/hooks` to review and trust the NotNow commands. Fresh installations keep the app in `%USERPROFILE%\.notnow\app`.

### Windows tray and settings

Open NotNow from the desktop shortcut or click its icon beside the Windows clock. Windows may put it in the hidden icons menu. Closing the window leaves the tray icon available for this session. By default, quitting from the tray icon's context menu pauses protection until you start NotNow again.

Setup creates a desktop shortcut and registers the tray to start at sign-in. The **Settings** gear controls both behaviors and whether protection pauses when the tray closes.

Open **Updates** to check the app and managed Skills against GitHub. Update actions appear only when there is something to apply. The app rebuilds and reopens after a successful update. **Update Skills** refreshes NotNow-managed copies from GitHub and preserves locally edited copies. Skills installed through a separate manager remain that manager's responsibility.

In **Processes → Running processes**, choose **Add game** or **Exclude** to save a rule immediately. Added processes appear in **Games** by executable name.

Use **Test detection** to show or hide live detection without taking focus or writing detection history.

* The sidebar controls protection, detection mode and language. Settings are saved locally. The interface supports English, Japanese, Korean and Simplified Chinese.
* **Games** lists local Steam and Epic installations. Toggle individual titles or select and clear all matches in the current search. Missing icons fall back to an initial.
* **Processes** accepts a process name, an .exe file or a running app from the current Windows session. The picker shows app icons when available and supports searching by app or exe name. A rule applies to every executable with that base name. Exclusions and disabled titles suppress foreground triggers. Manual DND, media, microphone, recent input and load rules still apply where enabled.
* **Recent activity** shows the latest 50 deferred operations. You can hold an item or approve one fresh retry after protection clears. Use Refresh to reload external changes.

The first launch builds the desktop helper locally. The Windows tray waits for clicks. Activity checks run on demand.

### Hosts

| Client | Tool gate | Review in conversation |
| --- | --- | --- |
| Codex CLI, Claude Code CLI | PreToolUse denial, tested with real local CLIs and synthetic model replies | UserPromptSubmit context |
| Gemini CLI | BeforeTool denial, protocol tested | BeforeAgent context |
| Cursor version 1 hooks | preToolUse denial, protocol tested | Manual |
| GitHub Copilot CLI | preToolUse denial, protocol tested | Manual |
| OpenCode, Cline, Windsurf, legacy Roo Code and other skill readers | Advisory skill only | Manual |

No guarantee extends to clients that skip hooks, to every editor extension or to desktop applications from the same vendor. See [integration details](docs/integrations.md) for exact locations, fallback steps and the WSL setup.

### Install the Windows Skill

Select **Shared Skill** on the **Agents** page to install the Skill for compatible readers. This option installs the Skill by itself.

The npm installer blocks other OS targets. The Skill is hidden from default third-party discovery so users go through NotNow’s platform check. Windows users can also connect a WSL session to the [Windows detector](docs/integrations.md#windows-and-wsl).

## Game and fullscreen protection

Choose a detection mode in the sidebar. **Test detection** shows which signals are currently active.

| Mode | Start automatic protection when… |
| --- | --- |
| Foreground game | A recognized game is in the foreground, including windowed games |
| Fullscreen | A foreground app fills the monitor, including borderless apps |
| Game or fullscreen | Either condition holds |
| Pointer in game | A recognized game is in the foreground **and** the pointer is over that window |
| Game running | A registered executable or a recognized Steam or Epic game is running in this session, including when minimized |
| All signals | Use all default signals, including running games, media, calls and recent input |

The mode persists. Manual DND, missing-signal safeguards and the default 30-second cooldown still apply. A launcher may include non-game software. Add unrecognized executable names to `games` or set `autoGames` to false for manual matching.

### Keep developing during a game

Hooks inspect common package scripts and compound commands without running them. A production bundle or wide build can wait while Git, editing, logs, focused tests and isolated headless checks continue. A denial suggests a smaller check. It never schedules the original command.

For a dedicated runtime, set `gameExecutables` to exact Windows paths. Automatic detection recognizes the usual bundled Minecraft Java runtime and skips known helpers such as Wallpaper Engine. For optional priority control, add a trusted worker path to `managedTools` in `config.json`, then start it with `notnow manage "C:\Tools\ffmpeg.exe" ...`. Only that new worker is managed. Its Normal priority drops during a detected game and returns after exit. Remove the path to opt out. See [supported workers and limits](docs/architecture.md#managed-workers).

## Advanced commands

The app uses a local runtime. For the command examples below, you can define `notnow` for the current PowerShell session using the standard installation path. For a different checkout, use its `bin\notnow.js` path.

```powershell
function notnow { node "$env:USERPROFILE\.notnow\app\bin\notnow.js" @args }
```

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
