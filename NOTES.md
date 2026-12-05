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

## In progress

- Build order per `AGENTS.md`. Step 1 complete and running.

## Next

1. ~~Step 1~~ — done (see above).
2. **Step 2:** JSON settings file + Settings window (server URL, model, truncation limits).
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