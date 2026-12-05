# NOTES.md — Debug Context Builder

Running log so a new session can continue from here. Update after every step.

## Done

- **2026-12-05** — Version control set up: `git init -b main`, repo-local identity
  (`mourninggrace` + GitHub noreply email), `.gitignore` (excludes bin/obj/publish/logs/db/
  archives), `README.md`, this `NOTES.md`. Private GitHub repo created and pushed.
- **2026-12-05** — **Build step 1 done.** Solution `DebugContextBuilder.sln` with 3 projects:
  - `src/DebugContextBuilder.Core` (classlib, `net10.0`) — pure logic, testable. Has `AppPaths`.
  - `src/DebugContextBuilder` (WPF exe, `net10.0-windows`) — `App.xaml` (ALL colors/brushes
    defined up front, incl. `AccentColor`), empty `MainWindow`, `Services/AppLogger`, and the 3
    global crash handlers in `App.xaml.cs` (Dispatcher / AppDomain / TaskScheduler).
  - `tests/DebugContextBuilder.Tests` (xUnit) — references Core; 4 `AppPaths` tests, all pass.
  - **Verified:** `dotnet build` clean (0 warn/0 err); `dotnet test` 4/4 pass; app RUN — window
    opened with title "Debug Context Builder", stayed alive 12s, closed cleanly; `app.log`
    written under `%LOCALAPPDATA%\DebugContextBuilder\logs\` with start + exit lines.

- **2026-12-05** — **Build step 2 done.** JSON settings + Settings window.
  - Core: `AppSettings` (defaults per AGENTS.md: server `http://127.0.0.1:8080/v1`, model
    `qwen4-35b-a3b`, MaxLogChars/MaxCodeChars 4000, timeout 15 min; `Sanitized()` clamps bad
    values) and `SettingsStore` (Load/Save indented JSON at an injectable path; missing or
    corrupt file → defaults, never throws).
  - App: `Services/SettingsService` (singleton, loads at first use, saves to
    `%LOCALAPPDATA%\DebugContextBuilder\settings.json`), `SettingsWindow` (server URL, model,
    both truncation limits, timeout; validates then saves), and a "Settings…" button on
    MainWindow. `App.OnStartup` now creates the window in code (no `StartupUri`) and honours a
    `--settings` flag to open Settings directly (used to verify the UI renders).
  - Tests: +7 `SettingsStoreTests` (defaults, missing file, round-trip, corrupt JSON, empty
    file, sanitize clamping, dir creation). Total 11/11 pass.
  - **Verified:** build clean; 11/11 tests pass; app RUN twice — MainWindow (title "Debug
    Context Builder") and SettingsWindow (title "Settings") each stayed open 12s and closed
    cleanly; log shows settings loaded with correct defaults. Settings window rendering proves
    the XAML resource crash from attempt #1 is avoided.

## In progress

- Build order per `AGENTS.md`. Steps 1–2 complete and running.

## Next

1. ~~Step 1~~ — done.
2. ~~Step 2~~ — done (see above).
3. **Step 3:** clipboard capture (`SendInput` Ctrl+C, save/restore clipboard), hotkey
   Ctrl+Shift+D via `RegisterHotKey`, show captured text. Verify in Notepad.
4. Then stop and let the owner review before steps 4–12 (parser, prompt builder, Event
   Viewer, VS Code detector, system info, LLM client, history, tray, publish).

## Known problems / decisions

- First attempt (`_old-attempt-2026-12-05/`) compiled but crashed on startup: `'AccentColor'
  resource not found` in XAML. Fix: define every `StaticResource` key in `App.xaml` FIRST and
  always RUN the app after each change — compiling proves nothing.
- The archive folder is git-ignored (kept locally for reference only).
- Do NOT touch the llama-server on port 8080; it is shared.
- .NET SDK installed: 10.0.404 (use this).
- Owner decision 2026-12-05: window should minimize to tray when not in use (full tray in
  step 11; until then, normal window with taskbar minimize is fine).
- Local LLM is slow (~20–25 tok/s): stream responses, 15 min timeout, one request at a time,
  visible Thinking state + Cancel.
- `--settings` startup flag (added step 2) opens the Settings window directly; it exists to let
  the app be run/verified headlessly. Normal use is MainWindow → "Settings…" (modal dialog).
  Both show the same `SettingsWindow`, which is why it no longer sets `DialogResult` (safe for
  both modal and modeless display).