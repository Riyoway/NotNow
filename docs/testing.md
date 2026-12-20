# Verification report

Run date 2026-12-19. Windows x64 release 10.0.26300, Node.js 22.23.4, npm 10.9.9. WSL2 used Ubuntu 24.04 with Linux Node.js 22.23.4 and a private state directory on the mounted Windows drive. All integration writes used temporary profiles. No real desktop window, game, production agent session or user input was controlled.

## Repeatable checks

```sh
npm test
npm run bench -- 25
npx skills add . --skill notnow --list
```

The Node tests need no package downloads. The skills CLI discovery check may fetch the external CLI. The benchmark uses a disposable home. On Windows it compiles a fresh probe. It reports only the timings and platform.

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
| Skill | Skill validator passed. skills CLI 1.11.0 listed one skill named notnow. An independent simulated checkout and streaming task exposed an early expiry subsequently fixed and covered by a regression test |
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

The last row uses the DND shortcut and a previously queued item. A normal GUI decision without manual DND also incurs probe cost. An initial denial adds a state write. Heavy work, status and diagnostics use pressure sampling. A prompt check without matching work skips sampling. There is no background polling cost. These figures describe latency on one machine, not CPU consumption or a guaranteed upper bound.
