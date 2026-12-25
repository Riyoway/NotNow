# Verification report

## Windows game protection checks, 2026-12-25

Windows x64 10.0.26300, Node.js 22.23.4. All 52 automated tests passed with zero skips. Installation and worker tests used disposable profiles. No game or anti-cheat was launched. The offscreen desktop fixture covered all four languages.

* Workload fixtures cover the package managers, bundlers, Rust and Tauri, Gradle and Maven, .NET and MSBuild, native builds, Docker, Python, FFmpeg and Blender. They include quoted separators, directory changes, malformed and recursive scripts, task scope and explicit parallelism. A script with a file-writing side effect was classified without creating the file.
* Synthetic foreground samples cover windowed, borderless and exclusive fullscreen hints, Alt+Tab, pointer mode, exclusions and cooldown. Native coordinate checks include a negative-origin second monitor. Local Steam and Epic fixtures include an ignored helper and a windowless game. Exact paths were checked against running Windows processes. The bundled Minecraft layout and a non-game Java path were tested as strings. A live false match for Wallpaper Engine disappeared after excluding its helper from automatic matching.
* A Windows fixture with a worker name was running before the simulated game started. Only the wrapped process moved from Normal to BelowNormal and back. A second game start and removal of the opt-in restored Normal while the game fixture continued. A separately started copy and the game process retained their priorities. The test also verifies argument quoting, output, exit status and disabled-by-default behavior.
* Three concurrent hook denials produced one pending operation. Two concurrent retries consumed one approval. Tests covered failed sampling, invalid settings, corrupt state, malformed input and quiet operations for all five adapters. No third-party client was forcibly crashed.
* Local Codex CLI 0.180.0 and Claude Code CLI 2.1.337 each completed a loopback denial and an approved fresh request. Gemini CLI, the Cursor v1 editor protocol and GitHub Copilot CLI were tested at the JSON boundary only. No desktop app parity, live third-party Skill selection or new WSL run is claimed.

### Hook latency

The same `node scripts/bench.js 12` harness ran first against an isolated export of `b227806` and then against this revision. One warm-up preceded 12 samples per path. Timings are median / p95 milliseconds. With 12 samples the reported p95 is the maximum. The game stand-in was the benchmark's own Node process registered by name with automatic discovery off. The disabled case still starts the hook. The quiet and GUI cases use manual DND. Results include process startup and exclude model time.

| Path | Before | After |
| --- | ---: | ---: |
| Probe without load | 215.2 / 326.3 | 218.6 / 233.6 |
| Probe with CPU and GPU counters | 636.4 / 655.1 | 637.8 / 683.3 |
| Disabled hook, release build | 89.1 / 95.4 | 89.2 / 95.8 |
| Enabled hook, release build during simulated game | 731.6 / 767.2 | 292.3 / 298.4 |
| Quiet Git hook | 88.8 / 95.3 | 88.2 / 97.6 |
| Repeated GUI denial | 90.9 / 96.8 | 92.7 / 95.6 |

The shorter protected build decision skips unnecessary load counters. The quiet path showed no consistent wall-clock improvement across runs. Another local run measured a 99.8 ms median for quiet Git. Small differences are sensitive to scheduling.

During one 11-second interval of the priority fixture, the native helper accumulated 78.1 ms of CPU time and the waiting Node launcher accumulated 0 ms at the available resolution. Their working sets at the end were 38.8 and 50.5 MiB respectively. This excluded startup and the worker itself, used exact paths with automatic store matching off, and sampled a single wrapper. The five-second interval trades reaction delay for two checks in about ten seconds. Avoid wrapping many tasks at once. The default installation has no worker monitor.

**Unverified** — real game FPS, frame times, total CPU and memory with protection on versus off, actual multi-monitor and fullscreen transitions, real launcher and Minecraft sessions, anti-cheat coexistence, and performance under prolonged gaming. The figures above cannot establish an FPS benefit.

## Historical baseline

Run date 2026-12-19. Windows x64 release 10.0.26300, Node.js 22.23.4, npm 10.9.9. WSL2 used Ubuntu 24.04 with Linux Node.js 22.23.4 and a private state directory on the mounted Windows drive. All integration writes used temporary profiles. No real desktop window, game, production agent session or user input was controlled.

## Repeatable checks

```sh
npm test
npm run bench -- 25
```

The Node tests need no package downloads. The benchmark uses a disposable home. On Windows it compiles a fresh probe and reports the timings and platform.

| Check | Result |
| --- | --- |
| Windows automated suite | 34 passed, zero skipped after adding desktop controls |
| Desktop UI | Offscreen WPF rendering of three views in four languages, switch clicks, filtered bulk selection, process rules and approval checks in isolated profiles |
| WSL automated suite | Earlier baseline before game modes. 18 passed, two Windows-specific checks skipped |
| Game modes | Windows catalog tests use synthetic Steam and Epic metadata, secondary libraries, malformed data and path boundaries. A live Steam installation was detected. Pointer and focus combinations were tested with synthetic signals |
| Windows helper | .NET Framework compilation, live input and shell readings, media and capture-session flags, CPU and GPU values observed. Identity-free value types checked. Tampered binary refused |
| Windows–WSL interop | Linux Node invoked the Windows executable. A timed DND setting written on Windows was visible in WSL. A record created by WSL was readable on Windows |
| Concurrent work | Eight concurrent deferrals collapsed into five distinct tasks. Two simultaneous claims yielded one release |
| Install/uninstall | Isolated npm prefix, local package link, CLI setup, hook registration, uninstall and npm removal. Pre-existing hooks, added settings and modified skills survived. Invalid JSON, duplicate keys and unsafe integers were rejected |
| Skill | An independent simulated checkout and streaming task exposed an early expiry subsequently fixed and covered by a regression test. Use the NotNow installer for platform checks |
| Protocol fixtures | Denials and safe calls for Codex, Claude Code, Gemini CLI, Cursor and Copilot CLI. Scoped later-turn context for Codex, Claude Code and Gemini CLI |
| Real local clients | Codex CLI 0.162.1 and Claude Code 2.1.337 each reached a local denial, recorded the operation and issued one matching retry following explicit approval |

The gaming, fullscreen transition, input, cooldown, pressure, missing-signal and timing cases use deterministic samples. The native probe was exercised on the real machine separately. There was no live game, anti-cheat, active broadcast or meeting test. No FPS, power, driver coverage, notification suppression or detection-accuracy claim follows from these results. Gemini CLI, Copilot CLI and Cursor were tested at the protocol boundary only. Skill discovery in every third-party client remains unverified.

## Windows tray measurements

An isolated Windows desktop test started the tray, opened the panel through the single-instance command and closed both. The tray used 35.2 MiB working set and 24.3 MiB private bytes over four consecutive 4-second intervals after warm-up. Reported CPU time increased by 0 ms in those intervals. Startup consumed CPU time. A separate sample included worker startup and reached 719 ms of CPU time over four seconds. The visible panel used approximately 125 MiB of working set in this test. Measurements depend on the local shell, runtime, display and library. The test used the window command rather than a physical click in Explorer.

Local Steam metadata supplied names and artwork for five installations. Epic catalog tests used synthetic manifests and the icon extraction check used a Windows executable. Validation with an installed Epic game remains outstanding.

## Real-client fixture

From the checkout, supply absolute executable paths. For example, on Windows use the native binaries behind any npm shims.

```powershell
node scripts/hosts.js "C:\path\to\codex.exe" "C:\path\to\claude.exe"
```

Review this optional script first. It creates temporary user homes, emits synthetic responses over loopback, and requests a harmless echo containing the visible-browser flag. It uses a placeholder key and no production model. The temporary Codex invocation uses the client's one-off hook trust bypass solely for the generated fixture hooks, with a read-only sandbox. Do not transfer that flag to normal usage. The test checks both the denial seen in the next model request and the queue's change to issued after a simulated user decision. It makes no claim that the client's separate execution permissions allow a given command.

The fixture caught an initial Windows launcher that failed in Codex. The tested PowerShell launcher now passes. The fixture does not test a client's interactive trust UI, or whether a model chooses to ask the user after receiving context.

## Wall-clock overhead

One warm-up and 25 sequential samples per path on the Windows machine above. Numbers are elapsed milliseconds including process startup where applicable. They include system scheduling noise and exclude host-side prompt/model processing. The one-time probe setup took 311 ms in this run.

| Path | Median | 95th percentile |
| --- | ---: | ---: |
| Windows probe without load counters | 238.9 | 317.0 |
| Windows probe with CPU and GPU sample | 629.6 | 745.9 |
| New Node process, safe shell hook | 88.8 | 95.4 |
| New Node process, repeated GUI denial under manual DND | 106.0 | 142.2 |

The last row uses the DND shortcut and a previously queued item. A normal GUI decision without manual DND also incurs probe cost. An initial denial adds a state write. Heavy work, status and diagnostics use pressure sampling. A prompt check without matching work skips sampling. This baseline had no managed workers. These figures describe latency on one machine, not CPU consumption or a guaranteed upper bound.
