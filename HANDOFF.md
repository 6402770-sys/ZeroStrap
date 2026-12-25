# ZeroStrap — development handoff

Read this first in a new session. Keep it short and factual; update it at each milestone.

- **Plan (scope + decisions):** ZeroStrap Expansion Plan v2 — https://claude.ai/artifact/YSqPU62S3HnVyMfXFLAmeU (sections 17–22 hold security rules, tests, roadmap, acceptance, files per phase).
- **Branch:** `zerostrap-expansion` (base `main`). **Released v3.1.0** on 2026-11-01: PR #2 merged into `main` (`1f03d44`), GitHub release `v3.1.0` (Latest) with `ZeroStrap-3.1.0-win-x64.zip` built locally (single-file, framework-dependent). The CI tag `release` job needs Bloxstrap's SignPath secrets and does not apply here; releases are created with `gh release create`.
- **Untracked, not ours:** `PR_DESCRIPTION.md` — leave it.

## v3.2.1 (2026-12-25) — error dialog on launch, `ITaskbarList.HrInit` — released
- **Symptom:** `NotImplementedException (0x80004001)` at `ITaskbarList.HrInit()` ~1 s into every Player launch (7 of 7 launches in the 22–24 Dec logs, all in one Windows session; gone after the 25 Dec reboot). The global handler opened the error dialog and then terminates ZeroStrap.
- **Cause:** on `TaskbarButtonCreated`, WPF calls `HrInit` for any window with a `TaskbarItemInfo` and throws if it fails. `HrInit` depends on the first `Shell_TrayWnd` having the `TaskbandHWND` property; on the owner's PC that window belongs to ZeroBar (ManagedShell). Why the property was missing in that session is not proven.
- **Change:** `UI/Utility/TaskbarButtonGuard.cs` hooks the message before WPF, checks `TaskbarProgress.IsAvailable`, and skips only the taskbar button progress when it fails (logged as `TaskbarButtonGuard::Hook`). Attached in `WpfUiWindow.OnSourceInitialized` and `ByfronDialog`.
- **Verified:** 1384/1384 tests (3 new in `TaskbarButtonGuardTests`, with a fake TaskbarList COM class). Fluent, FluentAero, ClassicFluent, Byfron and Custom dialogs: all throw without the guard, none with it. Not tried in a real Roblox launch.
- **Building on this PC:** the `wpfui` submodule is not initialised and SDK 6.0.428 (`global.json`) is not installed, only 11.0.100. The build above ran in a temporary clone with the submodule initialised and `global.json` removed.
- **Release:** version 3.2.1 in `ZeroStrap.csproj`, new `RELEASE_NOTES.md`, zip at `artifacts/ZeroStrap-3.2.1-win-x64.zip` (git-ignored; only `ZeroStrap.exe`, like 3.2.0). Same 49 bundled files as 3.2.0. Release tests 1384/1384. Real 3.2.0 and 3.2.1 executables checked with a simulated broken taskbar: 3.2.0 throws in all five dialogs, 3.2.1 in none.
- **Testing trap:** running a build from `%LocalAppData%\Temp` silently upgrades the installed ZeroStrap (`Installer.HandleUpgrade`), and pumping the dispatcher after `new App()` in a test runs the real startup.
- **Published like v3.2.0:** branch `release-3.2.1`, PR to `main`, `gh release create v3.2.1` with the local zip. Every install auto-updates on its next launch. **Confirmed on the owner's PC (2026-12-25):** 3.2.0 auto-updated to 3.2.1 and Roblox started without the error; the taskbar was healthy, so the guard itself has only run in the simulation.

## v3.2.2 (2026-12-25) — analytics removed — released
- Owner asked for it: everything posted to `services.zerostraplabs.com` (host does not resolve). Gone: `App.SendStat`, `SendLog` (would have uploaded the whole log on a crash in tag builds), `WebUrl`, `WebEnvironment`, the `EnableAnalytics` setting, and its options in the installer and the legacy settings page.
- Old `Settings.json` files still load; the two removed keys are dropped on the next save (`SettingsCompatibilityTests`). The three Analytics strings stay in the 36 `.resx` files, unused.
- Verified: 1385/1385 Release tests; both changed pages rendered.
- Published like v3.2.1: branch `release-3.2.2`, PR to `main`, `gh release create v3.2.2` with `artifacts/ZeroStrap-3.2.2-win-x64.zip`.

## Status (2026-11-01)

| Phase | Commit | State |
|---|---|---|
| Baseline (CI paths, tests project, PathValidator) | `f63bd99` | done |
| 0 Navigation (named Configure tabs, studio sidebar entries) | `ef06dc1` | done |
| 1 Update false-prompt fix | `ba25822` | done |
| 2 FastFlags page + editor UI rework | `1366252` | done |
| 3 Zero FastFlags collections | `4d7a144` | done |
| 4 About redesign | `201f94e` | done |
| 5a/5b Theme engine + Theme Studio UI | `960a372`, `634dc26` | done |
| 6a/6b Tokenisation; image/video backgrounds | `de0abaf`, `c9c9cf7` | done |
| 7a Mods Studio engine | `bea7c26` | done |
| 7b Mods Studio UI (Installed/Library/Conflicts, badge, counts) | `b2ad623` | done |
| 8a Mods import engine (`ModImporter`, extractor link/allowlist/limits, layouts) | `3791ff7` | done — 606/606 tests |
| 8b Mods import UI (drop zone, preview, install) | see `git log` | done — 617/617 tests, preview smoke-tested |
| 9 FPS Unlocker | — | deferred (do not build) |
| 10a Macro Studio engine (recorder, player, hotkeys, runtime, store) | `1c231d4` | done — adversarial review (17 findings) fixed |
| 10a Macro Studio list editor | `9cd8acf` | done — 1034/1034 tests, UI smoke-tested |
| 10b Macro Studio timeline, camera inspector, import/export polish | `8e8adf3` | done — 1072/1072 tests, timeline smoke-tested |
| 11a Macro engine: game-key shortcuts, 8 concurrent macros, shared key ownership | `11fbdc8` | done — 1147/1147 tests |
| 11b Macro Studio UI: Stop all, running dots, shared-shortcut note, in-game overlay | `3f0597c` | done — 1151/1151 tests, UI smoke-tested |
| 11c Background macro host (macros keep working with ZeroStrap closed) | see `git log` | done — 1158/1158 tests, hand-over smoke-tested |
| 12 (2026-12-01) launch fix, own Rich Presence, one tray icon, launch diagnostics, backups, game profiles | — | done — 1313/1313 tests; see "Phase 12" below |

## Phase 12 (2026-12-01)
- **Launch fix:** `OffsetLoader.LoadAsync(expectedBuild)` skips offset dumps for another build or with no `ClientVersion`; `MemoryFlagInjector` treats an unversioned dump as a mismatch (an unversioned ntgetwritewatch dump crashed Roblox at launch). Owner decided: keep the FVariables catalog and the Theo offset sources as they are (do not re-propose).
- **Rich Presence:** own Discord app `1577386842607718420`; small image = `IconZeroStrap.png` via raw GitHub URL on `6402770-sys/ZeroStrap` main (moving/renaming that file breaks the logo). Verified by owner in Discord.
- **One tray icon:** watcher menu has a Macros section; IPC in `Macros/MacroHostIpc.cs` + `UI/Utility/MacroHostClient.cs` (events `ZeroStrap-MacroHost-Alive/StopPlaying/TurnOff`, MMF `ZeroStrap-MacroHost-Status`, watcher presence `ZeroStrap-WatcherTray`). Not seen on screen yet.
- **Launch diagnostics:** `UI/Utility/LaunchFailureDiagnosis.cs`, `LastGoodFlags.cs`, `UI/Elements/Dialogs/LaunchFailureDialog`; `-nomemflags` launch flag. Dialog never shown on screen yet.
- **Backups:** `ZeroStrap/Backup/*` (.zsbackup zip + manifest, safety backup before restore, per-part rollback, keeps 10 automatic), System page card, `RestoreBackupDialog`. Real restore/restart and Export/Import dialogs not exercised. `.gitignore` got `!/ZeroStrap/Backup/`.
- **Game profiles:** `ZeroStrap/GameProfiles/*`, `GameProfilesPage`, `AddGameDialog`; flags merged into the version folder's ClientAppSettings.json for that launch (marker `GameProfileApplied.json`, cleaned up next launch), `-macroprofile <id>` for "only these macros". Owner confirmed profiles and backups work.

## Release v3.2.0 (2026-12-01)
Phases 12–13 plus the icons/Home charts round, released as v3.2.0 the same way as v3.1.0 (PR `zerostrap-expansion` → `main`, `gh release create` with a locally built single-file zip).

## Phase 13 (2026-12-01) — UI redesign + flag import/export
- **Navigation:** sidebar Home / Fast Flags / Game profiles / Mods / Macros / Appearance / System, Settings at the bottom. `ConfigurePage` removed; `ShellSection.FastFlags` (`FastFlagsSectionPage`: Flags, Collections, Engine settings, Catalog — hosts `FastFlagEditorPage.UseHostedLayout()` and `FastFlagsPage` in `PageMode` Collections/Engine) and `ShellSection.Settings` (`SettingsSectionPage`: Launch, Integrations, Shortcuts, About). Header: search + autosave status only.
- **Autosave:** `UI/Utility/AutoSaver.cs` + `AutoSavePolicy.cs` (700 ms tick, debounce, flush on close/Ctrl+S, Undo snackbar for flag changes). No Save button, no unsaved-changes prompt.
- **Home:** `OverviewPage` rewritten (Launch, chips, recent games from Roblox logs via `RecentGamesScanner.ScanSessions` + `HomeLogic`, recent changes with inline "See all").
- **Flags JSON:** `Utility/FlagJsonFile.cs` (string values, 2-space indent); Import/Export in the flag editor and in game profiles; profiles list user collections (`user:<id>`, `ProfileCollectionIds`).
- Slashed zeros on the owner's machine come from their system Segoe UI (Font Wizard), not the app; bundling Inter would fix it. Unverified: Home "Play", Undo snackbar on screen. Test packages ZS Test Alpha/Beta still in the real Mods store.

## Verification
- 2026-11-01 (11c): 1158/1158. Dev build: `-macrohost` starts and registers; opening Macro Studio made it hand over and exit; closing the window started a new host; with no Roblox it closed itself after 2:00 ("Roblox is not running"). NOT verified: the bootstrapper-started host during a real Roblox session (alongside the watcher), tray menu items, balloon tips.
- 2026-11-01 (11): `dotnet test ZeroStrap.Tests` → 1151/1151 (+79 new: `GameKeyMatcherTests`, `SharedInputArbiterTests`, concurrency block in `MacroRuntimeTests`, `MacroOverlayLogicTests`, `MacroOverlayWindowTests`). UI smoke at 1120×700 (`smoke11.ps1`, backs up and restores `%LocalAppData%\ZeroStrap\Macros`): "E" and Tab captured as shortcuts, game-key hint and "Also used by … — both start together." note render, two macros run side by side (running dots), Stop stops only the selected one, Stop all enables/disables correctly, header fits one row, overlay settings render. NOT verified (no Roblox here): physical key passthrough into Roblox, chat pause in a real chat box, concurrent macros in-game, the overlay over Roblox (windowed, borderless and exclusive fullscreen), overlay corner/fade on screen.
- 2026-11-01 (10b): `dotnet test ZeroStrap.Tests` → 1072/1072. UI smoke at 1120×700 (`smoke10b*.ps1`): hand-built macro, Tab captured as a key, Timeline view renders lanes/blocks, Zoom in/Fit, click-select + Delete, camera summary + preview, action toolbar on one row. Smoke macro removed. NOT yet exercised in the app: timeline drag/edge-resize/rubber-band/keyboard shortcuts, Discard/Keep-editing prompt, draft restore on return, .zeromacro drop import, export default name, Ease in/out preview, Light theme.
- 2026-11-01 (10a): `dotnet test ZeroStrap.Tests` → 1034/1034. UI smoke at 1120×700: editor renders, add Wait/Camera, shortcut capture rejects `w` and accepts F7, Run pauses with "Roblox isn't focused", Stop → Idle. With the window minimised: F7 starts and toggles off, Ctrl+Shift+End stops. Smoke scripts `smoke10a*.ps1`. Smoke macro removed from the real store afterwards.
- Macro items NOT yet verified with real input: recording via real hooks/Raw Input (SendKeys input is injected, so the recorder ignores it by design), hook-removal recovery, playback into a live Roblox window, UIPI warning against an elevated window.
- 2026-11-01: `dotnet test ZeroStrap.Tests` → 531/531 pass, 0 build errors.
- 2026-11-01: dev build UI smoke at 1280×800 — Mods Studio tabs, sidebar badge, Overview mod count render correctly.
- 2026-11-01: import preview smoke at 1120×700 with a crafted zip (wrapper folder detected, `.lua` rejected, README ignored). Install not run against the real store (engine tests cover it).
- Not yet done: Phase 7 acceptance "real Roblox launch with mods on then off restores originals"; a real-world mod pack install in the UI; real 2 GB / 20,000-entry archives (tests use injected limits).
- UI smoke scripts: `smoke7b.ps1`, `smoke8b.ps1` pattern — dot-source `zsui.ps1`, `Start-Shell 1120 700`, click by AutomationProperties.Name (e.g. "Import mod", "Choose zip", "Cancel import").

## Hard rules (from the plan; do not re-ask)
- `ZeroStrap/FastFlags/*` and `FastFlagManager.cs` are a black box. Use `IFlagStore` / `FastFlagWorkspace.Instance.Store` only.
- Memory injection + watchdog toggles stay visible and unchanged. Generic Fast Flag editor stays (UI-only rework).
- Collections replace (never merge) after confirmation, with undo. Pure FPS placeholder resolved at apply time, never written literally.
- About: "Zero — Project Creator & Maintainer"; Claude = primary AI development assistant.
- `Bootstrapper.ApplyModifications` is unchanged; Mods Studio writes the merged overlay into `Modifications\` and tracks ownership. Never touches `ClientSettings\` or files it did not write.

## Key locations
- Mods engine: `ZeroStrap/Mods/*` (`ModStudio`, `ModPackageStore`, `ModOverlayBuilder`, `ModConflictResolver`, `ModPathRules`, `LegacyModMigrator`).
- Mods UI: `UI/Elements/Shell/Pages/ModsStudioPage.*`, `UI/Utility/ModsStudioService.cs`, `UI/ViewModels/Shell/ModsStudioLogic.cs`.
- Archive safety: `ZeroStrap/Utility/SafeArchiveExtractor.cs` (shared by theme import; Phase 8 extends it).
- Themes: `UI/Theming/*`. Shell: `UI/Elements/Shell/*`.
- UI automation: dot-source a copy of `zsui.ps1` (UIAutomation helpers; `Start-Shell`, `Find-Name`, `Click`, `Shot`). Dev exe opens the shell with `-settings`; close any installed ZeroStrap first (settings lock).

## Known issues / leftovers
- Macro Studio: absolute MouseMoveTo may land off on mixed-DPI multi-monitor setups. Invalid drafts survive page navigation (static, in memory) but are lost if the app closes; the shell can't veto navigation, so "Keep editing" only applies to switching macros inside the page. Ruler/labels show slashed zeros (app font).
- Macro engine notes: Macros live in `ZeroStrap/Macros/*`, UI in `MacroStudioPage.*`, `MacroStudioLogic.cs`, `MacroStudioService.cs`, overlay in `UI/Elements/Overlay/MacroOverlayWindow.*` + `UI/Utility/MacroOverlayHost.cs` + `MacroOverlayLogic.cs`. Hotkeys run on their own message thread (not the UI thread).
- Shortcuts (phase 11): Ctrl/Alt/Win combos and F1-F24/End/Home/Ins/Del/PgUp/PgDn stay on RegisterHotKey (global, captured). Everything else ("game shortcuts": letters, digits, Space, Tab, punctuation, ±Shift) is watched by a WH_KEYBOARD_LL hook on the hotkey thread that never swallows input; `GameKeyMatcher` fires on the physical down transition only, ignores injected input, needs Roblox in the foreground, matches modifiers exactly, and pauses from "/" until Enter/Esc (pressed in Roblox). Escape, Enter and "/" are reserved. The hook exists only while a game shortcut is registered. Macros sharing a shortcut get one registration (`macro:a,b`); a press stops the playing ones of the group, otherwise starts all (group toggle, not per-macro flip). The emergency stop and its extra-modifier variants are refused for macros.
- Concurrency (phase 11): up to 8 macros (`MacroRuntime.MaxConcurrentMacros`); each run has its own `MacroPlayer`, `PrecisionDelay` (a shared one serialises waits) and `SharedInputArbiter` client. Ownership is a set per input: OS Down only when no other client owns it, OS Up only when the last owner releases; a run drops all its ownership when it ends (`Client.ReleaseAllOwned`); Stop all / emergency stop / shutdown sweep the arbiter under the runtime gate. Refused Ups (UIPI) stay pending in the arbiter and are retried by the runtime timer. A 9th start returns `TooManyRunning` and stops nothing.
- Background macro host (phase 11c): `ZeroStrap.exe -macrohost` (`UI/Utility/MacroBackgroundHost.cs`) runs the macros, overlay and a tray icon (Stop all / Open ZeroStrap / Turn off macros; runtime warnings as balloon tips) when no window does. Started by the bootstrapper on every Player launch and by the settings window on close if it ran the macros; exits at once if no enabled macro has a shortcut, 15 s after Roblox closes, or 2 min after start if Roblox never appears. Single owner via `MacroHostLock` (named mutex `ZeroStrap-MacroHost` held on its own thread + auto-reset event `ZeroStrap-MacroHost-Release`): opening Macro Studio asks the host to hand over (it releases keys and exits), closing the window releases the lock and starts a host. A host started while the window owns the macros waits 10 s, then quits. App startup retries the per-second log file name once for `-macrohost` (it can start in the same second as the watcher).
- Macro states (11d, after owner feedback): "Shortcut active" (= `Macro.Enabled`, switch in the list and in the editor) decides whether the key works, also with ZeroStrap closed; playing is separate (running dot, Stop/Stop all). The header button is "Test" (plays once now; a Roblox-only macro waits for Roblox and the page says so). Tray: "Stop playing macros" (shortcuts stay armed), "Turn off macros until next launch" (closes the host). The owner's logs showed the hand-offs worked; the confusion was Run = play now vs "activate".
- Known limits: chat pause only knows "/" → Enter/Esc; opening the chat by clicking it does not pause, and closing it by clicking away keeps shortcuts paused until Enter/Esc. A key-up missed by the hook is recovered after 1.5 s. Windows may silently drop a LL hook that times out (no re-install yet). The overlay is a topmost window: it will not show over exclusive fullscreen (unverified either way).
- Overview shows "Configuration: Unsaved changes" right after a fresh launch (pre-existing, not from 7b). Not investigated.
- Test packages `zs-test-alpha` / `zs-test-beta` from earlier UI testing exist in the real store `%LocalAppData%\ZeroStrap\Mods\Packages`; remove via Mods Studio once the owner agrees.

## Working method
- `/savvy-flow` 2.0: the Opus Architect designs/reviews; `savvy-opus` implements by default, `savvy-careful` for security/migration-critical code and independent audits. Workers get the files, spec excerpts and context they need.
- Targeted tests while building; full suite at each commit. One commit per phase.

## Next session — start here
0. Ask the owner for the phase 11 in-game checks: E/Shift+Q/Space/Tab shortcuts still type in Roblox and do nothing in Discord/browser; "/" chat pauses and Enter/Esc resumes; holding a shortcut key does not re-toggle; two macros holding W, stop one → W stays held; Stop all / Ctrl+Shift+End release everything; overlay appears bottom-left over windowed and borderless Roblox, is click-through, never steals focus, dims after ~4 s, brightens on start/stop, hides on Alt+Tab; behaviour in exclusive fullscreen.
1. Ask the owner to try the timeline interactively (drag to retime, edge-resize, rubber-band, Ctrl+wheel, Delete/Ctrl+D/Ctrl+G) and the manual macro checks (real recording + F9, playback in Roblox, elevated-window warning) if not yet reported.
2. All active phases (0–8, 10) are done; Phase 9 FPS Unlocker stays deferred. Decide with the owner on pushing `zerostrap-expansion` / opening a PR to `main` (nothing pushed yet).
3. Optional cleanup: remove test mod packages `zs-test-alpha` / `zs-test-beta` from the real store once the owner agrees; investigate the Overview "Unsaved changes" on fresh launch.
