# Architecture and operating limits

The common interface is a short-lived Node process. JSON over stdin/stdout matches the host contracts and keeps activation independent of a particular editor. A separate C# executable handles Windows interop. Both come from this tree. Detection uses no network client, account or telemetry. The optional worker wrapper lasts for one command.

## Optional Windows controls

`notnow tray` runs one event-driven WinForms notification icon per local state directory and Windows session. `notnow gui` also opens the settings window. The CLI compiles the desktop executable using the Windows .NET Framework compiler on first use. It reuses a checked build while the desktop sources and embedded resources match. The tray waits for shell events and local window commands. It performs no activity polling. Closing the WPF window releases its process and image buffers. The tray exits on user request or at sign-out.

The panel reads local launcher metadata in a worker task. It loads images for visible rows with up to two concurrent decoders. Steam cache images and executable icon resources are read locally. The UI reads game titles and icons locally. The probe compares paths locally. `disabledGames` stores the store name and a truncated digest of each deselected installation path. Moving a game can require selecting its preference again. `excludedProcesses` stores executable base names, which take precedence over game matching. Exclusions suppress foreground triggers including fullscreen and D3D while other signals remain eligible. `uiLanguage` defaults to `auto` and accepts `en`, `ja`, `ko`, or `zh-CN`.

The panel sends typed edits to a short-lived local Node process over stdin. The bridge reuses CLI settings validation, file locks and queue decisions. The last 50 entries show their creation time, operation, agent, status and reasons. Approval has the same scope as `resume ID --after`. The data directory and checkout must remain under the user's control.

The Windows installer creates shortcuts in the current user's Desktop and Startup folders. The links start the compiled Windows launcher, which reads the active desktop build and module paths from the local data directory. The settings page controls those links and the post-install launch. NotNow checks shortcut ownership before removing a link and preserves same-name files it did not create.

By default, a Windows desktop installation pauses protection while its tray icon is stopped. The tray process holds a local Windows event only while running. The detector checks this event before probing activity. Quitting the tray pauses existing deferred-operation gates without changing the protection switch. Starting it again restores the configured policy. CLI-only installations can operate independently of the tray.

Update actions run when selected. The Windows app fetches the official GitHub `main` branch and uses a fast-forward merge in a clean checkout. It rebuilds the probe and settings app as needed before handing off to the new tray process. Packed installs without a Git checkout can update managed Skills. The Skill updater downloads a bounded file over HTTPS and verifies each managed copy against its recorded hash. It keeps locally modified files. The tray uses the native ICO resource at the system's small icon size.

## Decision path

1. `bin/notnow.js` selects a CLI command or hook entry point. `src/adapters.js` normalizes client-specific tool names, arguments, working directories and session identities. Hook input stays in memory. Oversized or malformed input produces a generic error denial for pre-tool events and no context for prompt events.
2. `src/classify.js` recognizes common shell patterns and named tools. `src/hooks.js` skips the probe for ordinary file work and headless tasks under default rules. Manual DND can settle a hook decision without launching another process.
3. `src/platform.js` runs a verified local helper through a direct hidden process. `native/Probe.cs` samples the interactive Windows session. A 2.5-second timeout bounds the subprocess. The sample occurs before taking the queue lock.
4. `src/activity.js` merges observations, deadlines, manual override and pressure thresholds. Its policy selects relevant reasons for each class. `src/queue.js` reconciles existing records under the same lock as the decision. A denial returns the record ID and a quiet alternative. The agent must choose whether a replacement meets the original requirement.
5. For allowed operations, the adapter gives the client's normal permission flow control. Codex and Claude receive an empty JSON object. Cursor's preToolUse protocol requires an allow or deny field. The client remains responsible for actual execution.
6. `src/cli.js` exposes controls. `src/install.js` handles discovery, safe merges and a per-environment ledger of owned files and JSON groups. Skills are independent of the hook protocol.

To add an adapter, verify its current official contract and add a descriptor, output encoder and normalization case. Add a registration shape in the installer when necessary. Test safe calls, denials, malformed input, existing configurations, removal and the actual host before claiming live compatibility. To add another OS, implement the small sample interface in the platform module. Keep the policy and queue portable.

## Signals and cost

| Signal | Interpretation | Limits |
| --- | --- | --- |
| game | The foreground executable matches a configured name or a Steam or Epic install folder. The default mode also accepts a D3D fullscreen hint | Launchers can install utilities as well as games |
| runningGame | An enabled game process is running in the current Windows session, including minimized and windowless processes | Sampled on demand in all and game-running modes. Exclusions and game switches apply to each candidate |
| fullscreen | Foreground rectangle covers its monitor within two pixels | Includes borderless windows. The desktop and Explorer are excluded. Hidden borders and multiple displays can affect results |
| presentation, busy | Windows shell presentation, busy, unavailable, quiet or app states | A hint about potential interruptions. Shell coverage varies |
| meeting, broadcast | Configured meeting or broadcasting app is foreground | A preview may be idle. A background share can be missed |
| microphone | An active capture session on a default communications or multimedia endpoint | No stream is opened. Voice chat, recording and other apps can look alike |
| media | A system media session reports playing | Includes music. Unsupported players and muted video can be missed |
| recent, idle | Time since the last input event in this session | No key codes or pointer positions. Idle never cancels other evidence |
| cpu, gpu | Short CPU delta and busiest GPU engine estimate across processes | Load window is about 100 ms plus counter collection. Drivers, counter availability and processor groups affect results. Only heavy work is gated by load alone |

A positive observation acts immediately. Each non-input signal gets a release deadline. A short Alt+Tab after a sample therefore keeps protection active. Remaining in a busy activity refreshes the deadline on each sample. Recent input uses its own rolling threshold. CPU and GPU stay active above a lower release threshold until cooling. The normal gate samples on demand. The optional overlay and managed workers have their own lifetimes. It cannot infer a previous activity that ended before the first sample.

`status` persists deadlines and can start an approved item's retry window. `doctor` samples without committing those changes. A missing probe, unavailable last input, or simultaneous loss of shell and foreground geometry produces `unknown` protection by default. Missing optional signals are listed individually and do not freeze the whole system. Setting an ignored signal does not repair missing core detection.

## Workload classification

`src/workload.js` splits unquoted shell operators and inspects command positions, including common shell wrappers, changes of directory and package runners. A visible desktop action takes precedence over load, and load takes precedence over an otherwise headless test. Unknown commands and missing scripts default to ordinary work. Explicit tool mappings win. A broad production build, release artifact, render, transcode or container build can still be expensive with one worker. A single worker usually clears a parallelism-only signal. Three or more workers, auto or unbounded concurrency generally count as wide.

| Evidence | Examples of smaller independent checks |
| --- | --- |
| npm, pnpm, yarn or bun script, Next, Vite, webpack, Tauri bundle | Lint changed files or run one unit test |
| Cargo workspace, release build or configured jobs | [Check one crate with one job](https://doc.rust-lang.org/cargo/commands/cargo-check.html) |
| Gradle parallel build, Maven reactor or multi-threaded goals | Select one module and limit workers |
| .NET publish, solution build or MSBuild parallelism | Filter one test with existing outputs and `-m:1` |
| CMake, Make or Ninja parallel build | Inspect the cache or plan a single target with one job |
| Docker build, Compose rebuild | Validate the Compose configuration |
| Python packaging, parallel pytest, multi-worker Playwright | [Run one test without parallel workers](https://pytest-xdist.readthedocs.io/en/stable/distribution.html) |
| FFmpeg encode or Blender render | Inspect metadata or settings |

The recognizer reads fixed names in the effective directory, including `package.json`, Cargo and Gradle settings, Maven configuration, `Directory.Build.props`, a selected build directory's `CMakeCache.txt`, and pytest options. It checks common [npm lifecycle scripts](https://docs.npmjs.com/cli/v11/using-npm/scripts/). It never imports or runs project code. File data is cached for one request, with limits of 16 entries, 512 KiB per file and 1 MiB total. Expansion stops after eight nested levels, 128 command segments or 512 KiB of nested text. Dynamic shell syntax, aliases, inherited settings, workspace selection and arbitrary build scripts can escape these heuristics. Inspect the actual project before assuming a browser is isolated.

Allowed quiet hooks skip the queue, fingerprint and detector. On config failure, the default classifier still passes quiet work. Other operations return a generic diagnostic denial without creating approval. Corrupt state leaves quiet work available under valid policy. A malformed payload cannot establish that the request is quiet. Commands that need a gate take the normal queue lock. Load counters are skipped on heavy hooks when an enabled game signal already settles protection. Diagnostics still request counters. There is no cached clear decision shared across sessions.

## Game detection

`notnow mode` accepts `all` (default), `game`, `game-running`, `fullscreen`, `game-or-fullscreen` and `game-pointer`. The narrower modes exclude unrelated input, calls, playback and load triggers. They keep manual DND, explicit policy rules, queue decisions and cooldowns. A change of mode discards previous signal deadlines on the next sample. Missing required evidence triggers the configured unknown policy.

`all` and `game-running` check the current Windows session for game processes. The probe checks explicitly registered executable names first and reads the Steam and Epic catalogs at most once during the running-game check. When the overlay is enabled it can display one matching executable. Normal hooks receive a boolean. Foreground exclusions apply to the matching process and do not suppress a different running game. The regular release delay starts after the last observed match. The other game modes still require the foreground window.

The Windows helper uses [limited process queries](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-queryfullprocessimagenamew) for the foreground executable. It compares directory boundaries against Steam libraryfolders.vdf and appmanifest files, and Epic .item and LauncherInstalled.dat records. These are best-effort local formats. Custom paths, missing metadata, helper processes and software bundled with games can produce misses or false matches. No store login, game memory access or executable directory crawl is involved. The optional `notnow games` diagnostic counts existing installation directories per store even if automatic matching is disabled.

In `game-pointer` mode, [GetCursorPos](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getcursorpos) and [WindowFromPoint](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-windowfrompoint) identify the window beneath the pointer. Its [root window](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getancestor) must match the foreground game. Hover alone is insufficient. This is a point-in-time hit test, not a mouse capture or raw input check. Overlays and hidden or locked pointers can affect results. Prefer `game` for controller play. Only a boolean leaves the helper for this check.

Automatic folder matches skip known support tools such as Steam helpers, crash reporters, Wallpaper Engine and anti-cheat launchers. Explicit game rules still work. With automatic detection on, a `javaw.exe` under the conventional `.minecraft\\runtime\\<runtime>\\windows-<arch>\\<runtime>\\bin` layout also qualifies. Java itself does not identify a game. For another launcher or a dedicated runtime, set `gameExecutables` to exact Windows paths. A shared executable used for multiple purposes is ambiguous. No title or command line is read to resolve it. Choose a dedicated runtime or manual DND. A minimized foreground window does not count as covering a monitor. Running-game detection still covers minimized games.

## Managed workers

Only use this on Windows with trusted, non-interactive local executables. After rebuilding the detector with `notnow setup`, merge the desired keys into the user config. Both arrays default to empty. For example, a dedicated game runtime and one encoder can be configured together.

```json
{
  "gameExecutables": ["D:\\Games\\DedicatedRuntime\\bin\\javaw.exe"],
  "managedTools": ["C:\\Tools\\ffmpeg\\bin\\ffmpeg.exe"]
}
```

Run a new job explicitly, for example `notnow manage "C:\Tools\ffmpeg\bin\ffmpeg.exe" -i input.mkv output.mp4`. This launches a real process with its own arguments and streams, without a shell. It returns the worker's exit code. Never use it to retry deferred work without review. It cannot adopt an existing PID. Normal jobs started outside the wrapper remain unmanaged.

* `native/Managed.cs` accepts only explicitly listed paths to ffmpeg, rustc, clang, clang++ or cl executables. It excludes Windows, known game locations, reparse points, registered games and exclusions. Use a private install directory. These checks do not authenticate a binary replaced by someone with write access.
* The helper keeps the direct child's creation handle and verifies the image on that handle. It changes only an initially Normal worker to BelowNormal. It restores Normal after game exit or opt-out while the priority is still the one it set. An external priority change ends management. There is no PID registry, process suspension, termination, GPU control or descendant traversal. [Windows can propagate a lower priority to new child processes](https://learn.microsoft.com/en-us/windows/win32/procthread/scheduling-priorities). Prefer leaf workers. The wrapper cannot restore an inherited setting in a different process.
* During each wrapped job the helper checks immediately and about every five seconds, reusing its initial store catalog and rereading the enable switch when the state timestamp changes. This uses running-game detection independently of the foreground gate mode, cooldown and manual DND. It honors game exclusions, `autoGames`, the global enable switch and required tray presence. No CPU or GPU counters run in this loop. Each wrapper adds a waiting Node process and a native helper, so avoid wrapping fleets of short compiler tasks.
* Remove the path or set `managedTools` to `[]` to restore and detach at the next check. The job continues. The helper waits for its exit. A crash, loss of rights or abrupt wrapper termination can prevent restoration. Check the worker priority manually in that case. Let wrapped jobs finish before replacing the detector. Build parallelism is a suggestion for a reviewed future invocation. No build settings are rewritten.

## Configuration

Run `notnow setup` and edit the UTF-8 JSON file shown by `notnow config`. The default home is `~/.notnow`. Changes apply on the next call. A partial file inherits defaults. Unknown keys and invalid types are rejected.

```json
{
  "mode": "all",
  "autoGames": true,
  "games": ["example-game.exe"],
  "meetingApps": ["ms-teams", "zoom"],
  "broadcastApps": ["obs64"],
  "recentSeconds": 15,
  "idleSeconds": 120,
  "cooldownSeconds": 30,
  "cpuThreshold": 85,
  "gpuThreshold": 85,
  "releaseMargin": 10,
  "reminderMinutes": 60,
  "approvalMinutes": 30,
  "afterMaxHours": 24,
  "ignoreSignals": [],
  "unknown": "protect",
  "policy": { "capture": "always", "heavy": "protect" },
  "tools": { "mcp__isolated_tests__run": "headless" }
}
```

* Defaults for `games` and `meetingApps` are empty. The default broadcast list is `obs64`, `obs32` and `streamlabs desktop`. Use process base names, case insensitive, optionally with .exe. No wildcard matching.
* The example shows default timings and thresholds. All numbers are non-negative integers. Idle must be at least the recent input threshold. The margin must be less than both percentage thresholds. Set cooldown to zero to remove release delays. Set reminder minutes to zero to suppress hook reminders. Approval minutes must be positive. After-activity waiting is capped at 1–168 hours.
* `ignoreSignals` takes names from the table except idle, which is informational. `unknown` accepts `protect` or `allow`. Manual DND still protects under the latter setting.
* `tools` maps exact, case-sensitive host tool names to classes. Treat a browser as headless only after confirming isolation. Shell scripts and MCP implementations can hide side effects. No classifier executes code to inspect it.
* `policy` and `tools` default to empty maps. The `safe` and `headless` classes normally pass. The `input`, `focus`, `browser`, `gui`, `notification` and `capture` classes use activity protection. `heavy` ignores recent input alone but also respects load. Override a class with `allow`, `protect` or `always`. Always requires review even when clear, so only an explicit immediate approval can release that class. Existing deferrals can still need review even after a policy change. Disabling the gate bypasses protection entirely.

## Persistence and approval

The user-owned state file contains a version, enable switch, DND reason and expiry, release deadlines and queue records. Deadlines and queue timestamps use Unix milliseconds. Temporary files are flushed and renamed in the same directory. A short-lived directory lock serializes cooperative processes across Windows and WSL. An abandoned lock is never forcibly broken. Operations are serialized per state file, not across independent copies.

A record contains a random ID, source, agent, task, directory, sanitized intent, operation class, reasons, optional dependencies, timestamps, status and approval metadata. Native task IDs are shortened hashes of the session ID. Manual task labels are preserved. The full request fingerprint includes sorted argument keys, agent, task, directory and class. The workspace fingerprint covers the real directory and filesystem identity. Neither fingerprint verifies the semantic content of a project. Changing arguments creates a different request, and a fresh operation during a clear period may be allowed normally.

A new item is pending and requires approval. The user can hold it indefinitely, approve a time window, skip it or cancel it. A claim or a fresh matching pre-tool call checks timing, activity, dependencies and directory identity. It changes the record to issued atomically before returning permission to proceed. A second simultaneous claim cannot consume the same approval. The agent must confirm success with `done`. Expired unused approvals return to pending. This design avoids automatically replaying historic calls, including after a crash. Recheck task relevance, files, destination, account and host permissions yourself before using a grant.

## Privacy and security boundary

Ordinary protection checks reduce foreground process names to booleans in memory. The live overlay also displays the executable name and its application description when available. These details are read only while the overlay is open and remain in memory. It shows game matches separately from the reasons protection is active. The helper does not read window titles, capture media content, log input, inject into games, take screenshots or keep a historical list of applications. No raw commands, tool payloads, transcript contents or prompts are written by NotNow. Paths, labels, tool names, coarse reasons and timestamps can be sensitive. Keep descriptions short and free of secrets. Closed records remain local for dependency resolution and review. Fingerprints are for matching and can be guessable.

The state directory, local executable, hook commands, checkout and user account form one trust domain. Protect them with user-only OS permissions. Probe hashes detect accidental modification and source mismatches. They do not establish authenticity against a local writer who can also replace the metadata. A same-user agent can change settings or invoke approval commands. The skill requires an explicit human decision, but the CLI cannot verify who typed a command. Host sandboxing and permissions remain necessary.

Automatic detection, classification and priority control make no network requests. Explicit updater actions contact GitHub. A host may include returned decisions, CLI output or tool logs in its own model context. Avoid pasting queue data into shared channels. The optional test fixture listens on loopback only and is never started by the installed integrations.
