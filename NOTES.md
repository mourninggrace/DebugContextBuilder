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

- **2026-12-05** — **Build step 3 done.** Clipboard capture + global hotkey Ctrl+Shift+D.
  - Core: `CaptureResult`/`CaptureOutcome` + `CaptureDetector` (pure, testable decision logic).
  - App: `Services/NativeMethods` (P/Invoke: `RegisterHotKey`/`UnregisterHotKey`, `SendInput`
    with the full `INPUT` union), `Services/HotkeyManager` (hooks the window's `HwndSource`
    WndProc, registers Ctrl+Shift+D with `MOD_NOREPEAT`), `Services/ClipboardCaptureService`
    (snapshot clipboard → clear → `SendInput` Ctrl+C → poll up to 1.5s → restore). MainWindow
    now shows the captured text in a read-only box plus a status line, and fires capture on the
    hotkey.
  - Tests: +11 `CaptureDetectorTests`. Total 22/22 pass.
  - **Verified end-to-end in Notepad:** opened Notepad with known text, selected it, fired
    Ctrl+Shift+D; app logged "Hotkey Ctrl+Shift+D pressed." then "Captured 65 characters", and
    the captured text matched the Notepad selection exactly (test marker present). Window stayed
    open 12s. Build clean, 22/22 tests.

- **2026-12-05** — **Build step 4 done.** Error parser (pure Core logic).
  - Core: `ParsedError` (Language, ErrorType, Message, FilePath, LineNumber, StackTrace, RawText,
    `HasStructure`) + `ErrorParser.Parse` — heuristic, never throws, classifies C#, Python,
    JavaScript, PowerShell, or Generic (Unknown for blank input). Pulls exception type, message,
    file:line, and stack frames where present.
  - Tests: +20 `ErrorParserTests` (blank/degenerate, raw-text preservation, one full case per
    language, Unix-style C# path, Python traceback w/ and w/o message, JS Node + uncaught,
    PowerShell command error, generic single/multi-line, 5 malformed-input no-throw cases).
    Total 42/42 pass.
  - **Verified:** build clean (0 warn/0 err); 42/42 tests; app RUN — window stayed open 12s and
    closed cleanly (no startup regression; Core is referenced by the WPF exe).

## In progress

- Build order per `AGENTS.md`. Steps 1–4 complete and running.

## Next

1. ~~Step 1~~ — done.
2. ~~Step 2~~ — done.
3. ~~Step 3~~ — done (see above).
4. ~~Step 4~~ — done (see above).
5. **Step 5:** prompt builder — structured template that fits the truncation limits, with a
   "copy to clipboard" action. Pure Core logic + tests; wire a Copy button into MainWindow.
6. Then stop and let the owner review before steps 6–12 (Event Viewer, VS Code detector, system
   info, LLM client, history, tray, publish).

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
- `SendInput` requires the FULL `INPUT` struct (union of MOUSEINPUT/KEYBDINPUT/HARDWAREINPUT,
  `Marshal.SizeOf` = 40 on x64). Declaring the union with only `KEYBDINPUT` gives 32 bytes and
  SendInput silently returns 0 (no input delivered). `NativeMethods.INPUT` is correct; keep it.
- Automated capture testing needs the target window focused. From a background shell,
  `SetForegroundWindow` alone fails; tapping Alt via `SendInput` first unlocks the foreground
  switch. Windows 11 Notepad is a packaged app, so find its real window via
  `Get-Process notepad | ? MainWindowHandle -ne 0`, not `Start-Process`'s return value.
- `ErrorParser` is deliberately heuristic and must NEVER throw (blank → Unknown, malformed →
  Generic). Two regex traps hit while writing it: (1) a `file.cs:line N` path pattern must anchor
  the path to a drive letter or `/`, else it swallows the leading `at Namespace.Method() in `
  text of a stack frame; (2) any `^`-anchored frame pattern needs `RegexOptions.Multiline`, else
  frames after the first line are invisible and C# misclassifies as Generic.