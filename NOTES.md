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

- **2026-12-05** — **Build step 5 done.** Structured prompt builder + copy-to-clipboard.
  - Core: `PromptBuilder` (`PromptBuildResult`, `Build`, `BuildFromText`, `Instruction`) — builds a
    self-contained prompt (instruction + `## Detected error` summary + `## Stack trace` +
    `## Error text` + closing question) so copy-paste works with no app/LLM. Truncates the error
    text at `maxErrorChars` (from `SettingsService.MaxLogChars`) and appends a note telling the
    user what was cut; `maxErrorChars < 1` is clamped to 1. Pure logic, no Win32.
  - App: MainWindow reworked to a `TabControl` — "Prompt" tab (read-only built prompt) and
    "Captured text" tab. On capture it parses + builds the prompt, enables a **"Copy prompt"**
    button (`Clipboard.SetText`, works with the LLM server off), and the status line reports
    truncation when it happened. Added an `IsEnabled=False` dim trigger to the base Button style.
  - Tests: +15 `PromptBuilderTests` (structure/sections, instruction present, truncation incl.
    exactly-at-limit and body-length, clamped-zero, empty/blank guards, language labels).
    Total 57/57 pass.
  - **Verified end-to-end:** captured a known error in Notepad (65 chars), the built 511-char
    prompt was copied to the clipboard via the Copy button and read back — it contains the test
    marker, the `## Detected error` header, and the instruction. Clipboard correctly empty after
    capture (restore works). Window stayed open; build clean (0 warn/0 err); 57/57 tests.

- **2026-12-06** — **Build step 6 done.** Event Viewer reader folded into the prompt.
  - Core: `EventLogEntry` (plain record, incl. `RepeatCount`) + `EventLogFormatter` (pure):
    dedupe by (log, provider, ID, first 200 chars of whitespace-normalized message) keeping the
    most recent occurrence with a repeat count; newest-first ordering; per-message 300-char cap;
    max 20 entries; character budget with a visible "N more event(s) omitted" note. An empty
    input list still yields a section that explicitly says "no events found" (useful for the
    model — it knows we checked). `PromptBuilder.Build`/`BuildFromText` take an optional
    `recentEvents`: the section is inserted between the error text and the closing question;
    `null` builds no section at all (step-5 output unchanged).
  - App: `Services/EventLogService` — new NuGet package `System.Diagnostics.EventLog` 11.0.0
    (latest; compatible with net10.0-windows). `EventLogQuery` XPath filters Level 2/3
    (Error/Warning — Critical deliberately excluded, AGENTS.md says Error/Warning) and
    `TimeCreated[timediff(@SystemTime) <= 1800000]` (30 min). Per-log 500-record scan cap and
    per-log try/catch: an inaccessible/disabled log degrades to "no entries" + a warning, never
    breaks the capture flow. MainWindow reads events via `Task.Run` (UI never blocks) and the
    status line reports how many events were included / that truncation happened.
  - Tests: +15 `EventLogFormatterTests` (dedupe collapse/keep-most-recent/count, 200-char prefix
    matching, whitespace variants, newest-first ordering; empty/single/repeat/over-cap/over-budget/
    huge-message/tiny-budget formatting) + 4 `PromptBuilder` events-integration tests.
    Total 76/76 pass.
  - **Verified end-to-end:** Notepad capture → copied 724-char prompt contains a REAL event
    entry (`Application | Warning | ID 4096 | VBScriptDeprecationAlert`) between the error text
    and the closing question, plus marker/instruction/`## Detected error` checks all pass.
    That event's message is genuinely empty (cross-checked: `Get-WinEvent` shows `[]` too), so
    the formatter's "(no message)" is correct. Window stayed open ~15s; build clean; app.log
    shows the full lifecycle with no warnings/errors.

- **2026-12-06** — **Build step 7 done.** VS Code detector folded into the prompt.
  - Core (pure): `VsCodeTitleParser` (real title formats verified on this machine:
    `sample.cs - Visual Studio Code`, `sample.cs - vscode-test - Visual Studio Code`,
    `Welcome - vscode-test - Visual Studio Code`; ASCII hyphen separator, em dash accepted for
    older builds; strips `●` dirty marker and " (Workspace)" suffix; last segment must be exactly
    "Visual Studio Code") + `CodeContext`/`CodeContextSection` + `CodeContextFormatter`
    (`## Active VS Code file` section: ±25 lines around the error line when the captured error
    plausibly points at the open file, right-aligned line numbers, language fence from extension
    map, `MaxCodeChars` budget with "N more line(s) omitted" note; every degradation — no window,
    no file editor, unresolved path, read error, empty file — produces an explicit honest note).
    `PromptBuilder.Build`/`BuildFromText` take an optional `codeContext` section (inserted after
    events, before the closing question; null = step-6 output unchanged) + `CodeWasTruncated`.
  - App: `Services/VsCodeService` — `EnumWindows`/`GetWindowText`/`IsWindowVisible`/
    `GetForegroundWindow` added to `NativeMethods`; foreground VS Code window wins, else topmost
    in Z-order. Path resolution order: (1) captured error's own path when it names the same file
    and exists; (2) folder hint from title → `%APPDATA%\Code\User\workspaceStorage\<hash>\
    workspace.json` `"folder"` file-URI (→ local path via `Uri.LocalPath`, strip leading `/`
    before drive letter — verified) matched on last segment, newest `workspace.json` wins;
    (3) unresolved → section says so. Files > 5 MB skipped; never throws. MainWindow parses the
    error ONCE (the detector needs it), reads code context via `Task.Run`, status line reports
    what was found.
  - Tests: +13 `VsCodeTitleParserTests`, +16 `CodeContextFormatterTests` (degradations, windowing/
    clamping, budget truncation w/ closed fence, fence languages, `SelectErrorLine`) + 3
    `PromptBuilder` code-section integration tests. Total 114/114 pass. One real bug caught by a
    test: `SelectErrorLine` treated same-NAME-different-directory paths as the same file; now a
    full path equality is required when the resolved path is known.
  - **Verified end-to-end (harness `prompt-copy-test-step7.ps1`, both modes):** with VS Code open
    on `vscode-test\sample.cs` (13 lines, `// boom` at line 10): mode `path` — error text carries
    the full path → resolved via error path, snippet says "Around line 10 of 13", fence
    ` ```csharp `, line 10 content in clipboard; mode `workspace` — error text has no path →
    resolved inside workspace via workspaceStorage, whole file shown. App window stayed open 11s;
    build clean (0 warn/0 err).
  - Known limitation (accepted for MVP): VS Code titles contain file/folder NAMES only. A file
    outside any open folder AND with no path in the captured error stays unresolved (the section
    says so). `storage.json`'s `recentlyOpenedPathsList` was checked and rejected (empty/absent).
- **2026-12-06** — **Build step 8 done.** Basic system info in the prompt.
  - Core (pure): `SystemInfoSnapshot` (all fields optional; `Is64BitProcess` is `bool?` so
    unknown stays unknown — a test caught that a plain bool would lie "(32-bit process)") +
    `SystemInfoFormatter.FormatSection` → `## System information` bullets (OS + registry edition +
    arch, .NET runtime + bitness, CPU count, memory, system-disk free/total), `(unknown)` per
    missing item, char budget with "[… N system info line(s) omitted …]" note.
    `PromptBuilder` takes an optional `systemInfo` section (after the code section, before the
    closing question; null = step-7 output unchanged) + `SystemInfoWasTruncated`.
  - App: `Services/SystemInfoService.Collect()` — `RuntimeInformation` + registry
    `ProductName`/`DisplayVersion` + `GC.GetGCMemoryInfo().TotalAvailableMemoryBytes` +
    `DriveInfo` for the Windows drive. **No environment variable values, no usernames, no
    secrets** (AGENTS.md hard rule). Every item degrades to unknown individually; never throws.
    MainWindow collects it via `Task.Run` with its own status line.
  - Tests: +6 `SystemInfoFormatterTests` + 3 `PromptBuilder` integration tests. Total 126/126 pass.
  - **Verified end-to-end:** harness run with VS Code open on `sample.cs` — clipboard prompt
    contains the full section in order (error → events → VS Code file → system info → closing
    question), e.g. "OS: Windows 10 Pro (26H2), Microsoft Windows 10.0.26300 (X64)" / "Runtime:
    .NET 10.0.15 (64-bit process)" / "CPU: 32 logical processor(s)" / "Memory: 63.7 GB total" /
    "System disk: 909.6 GB free of 3814.4 GB". Note: the registry on this machine reports
    "Windows 10 Pro" even for a Win11-era build — we render what the registry says, honestly.
    App window stayed open 11 s with the freshly built binary; build clean (0 warn/0 err).

- **2026-12-06** — **Build step 9 done.** Streaming local-LLM chat window.
  - Core (pure): `ChatMessage` (role + content; system/user/assistant), `LlmStreamParser`
    (incremental SSE parser: handles chunks split across reads, `data: [DONE]`, ignores
    non-JSON/comment lines; extracts `choices[0].delta.content` and `delta.reasoning_content`
    separately), `LlmRequestBuilder` (builds the `/chat/completions` JSON body: model,
    messages, `stream: true`, temperature 0.2 — via `System.Text.Json`, no SDKs).
  - App: `Services/LlmClient` — one static `HttpClient` (`Timeout = InfiniteTimeSpan`; the
    per-request 15-min limit comes from a linked CTS so the static client never fires a spurious
    timeout). Reads the SSE stream line-by-line, invokes `onDelta` inline (caller marshals to
    the UI thread). Failures map to `LlmServerUnavailableException` with a human message that
    always mentions the "Copy prompt" fallback (connect refused / DNS / 404 / non-200 /
    timeout). User Cancel rethrows `OperationCanceledException` untouched.
  - `ChatWindow`: shows the built prompt as the first user turn; streams the answer live into a
    scrollable TextBlock; reasoning goes into a collapsed `Expander` ("Reasoning (hidden — click
    to expand)"); status line shows live char counts; **Cancel** button cancels mid-stream;
    Ctrl+Enter sends a follow-up (plain Enter = newline in the follow-up box). Follow-ups send
    full history (user + assistant answers; reasoning is EXCLUDED from history to keep prompts
    small on the slow local model). `BtnAskAi` on MainWindow opens it (enabled once a prompt is
    built). Errors land in the status line, not a crash.
  - **Real bug found by the E2E harness and fixed:** delta UI lambdas are marshalled with
    `Dispatcher.BeginInvoke`, which can run AFTER the stream finished — the queued "Answering…"
    status overwrote the final "Done — N characters." Fix: a `_streamGeneration` counter,
    bumped on every send and again in `finally`; queued lambdas whose generation no longer
    matches are stale and skip the UI entirely.
  - Tests: +28 in `LlmClientLogicTests` (parser: single/multi-chunk, split-across-reads,
    [DONE], reasoning-only, content-only, both, malformed lines ignored; request builder:
    JSON shape, message order, stream flag; ChatMessage basics). Total 154/154 pass.
  - **Verified end-to-end (harness `chat-e2e-test.ps1` against a FAKE SSE server, port 18234 —
    never touches the real server on 8080):**
    - Phase A: hotkey capture from Notepad → prompt built → Chat window opens → first request
      logged (`1 message(s)`) → answer streams to "Done — 32 characters." → reasoning expander
      present (collapsed) → follow-up sends `3 message(s)` (user/assistant/user; reasoning
      excluded) → second turn completes → Cancel mid-stream sets "Cancelled." and re-enables Send.
    - Phase B (nothing listening on the port): status shows "Could not reach the local LLM
      server at http://127.0.0.1:18234/v1. Is llama-server running? You can still use "Copy
      prompt"…"; app stays alive; **Copy prompt works with the server off** — log confirms
      "Prompt copied to clipboard (949 characters)."
    - App window alive 11 s after the final build; build clean (0 warn/0 err); log contains no
      unhandled exceptions (the one ERROR entry is the expected, handled
      `LlmServerUnavailableException` from Phase B, logged with stack for debugging).

- **2026-12-06** — **Build step 10 done.** SQLite chat history (save / list / reopen / delete).
  - Core: `Microsoft.Data.Sqlite` **11.0.0** (latest). `HistoryStore` (db path injectable;
    idempotent `Initialize()`; `PRAGMA foreign_keys = ON` per connection; short-lived
    connections per operation; `SaveSession` insert-or-update in a transaction — update replaces
    the whole message list and preserves `created_utc`; `ListSessions` ordered by updated desc
    with `MessageCount`; `GetSession`; `DeleteSession` cascades via FK; `DeleteAllSessions`).
    Schema: `Sessions(id, title, created_utc, updated_utc, model)` + `Messages(id, session_id FK
    ON DELETE CASCADE, role, content, reasoning NULL, created_utc)` + index on `session_id`.
    Timestamps are ISO-8601 round-trip ("O") UTC strings. DB: `%LOCALAPPDATA%\DebugContextBuilder\
    history.db` (`AppPaths.GetHistoryFile` already existed).
  - Core: `ChatMessage` extended with optional `Reasoning` (reasoning is stored and re-displayed
    but NEVER sent back to the model — `LlmRequestBuilder` only serializes role + content).
    `ChatSession` / `ChatSessionSummary` records; `SessionTitle.FromPrompt` (pure): prefers the
    `- Message:` line, falls back to `- Type:`, then the first content line (skips blanks,
    headings, code fences — tracks fence state — and bullets); collapses whitespace; truncates at
    70 chars with `…`; `(untitled session)` when nothing usable.
  - App: `Services/HistoryService` (singleton, same pattern as `SettingsService`); `HistoryWindow`
    (ListView of sessions, Open / Delete / Close, all store calls wrapped — a broken db degrades
    to a status line, never a crash); `BtnHistory` ("History…") on MainWindow. `ChatWindow`:
    every completed turn persists (`PersistSession`; first save creates the session with the
    derived title, later saves update the same id; failures → status line + log); new ctor
    `ChatWindow(ChatSession)` reopens a session (renders all turns incl. reasoning expanders,
    enables input, nothing auto-sent; follow-ups continue and update the same row). Cancelled or
    failed first turns save nothing — history stores completed exchanges only.
  - Tests: +19 (`HistoryStoreTests`: schema idempotency, round-trip incl. reasoning/unicode/
    50k-char content, update replaces messages + preserves created_utc, list ordering + counts,
    delete cascade, delete-all; `SessionTitleTests`: real `PromptBuilder` output agreement,
    Message/Type/fallback/heading-fence skipping, truncation, whitespace collapse, untitled).
    Total **173/173** pass.
  - **Verified end-to-end (harness `history-e2e-test.ps1`, fake SSE server on 18234; the
    user's real history.db is moved aside and restored afterwards):**
    - Phase 1: capture → ask → "Done — 32 characters." → log "Session saved to history (id=1,
      2 messages, title='marker HISTE2E555 boom')." → history.db created.
    - Phase 2 (app killed and restarted): History window lists 1 row containing the marker →
      Open → "Session loaded (2 messages)." → answer text visible, reasoning expander present →
      follow-up completes and saves with the SAME id (update, not duplicate; row count still 1).
    - Phase 3: select → Delete → "Deleted "marker HISTE2E555 boom"." → 0 rows → app alive.
    - **Real bug found by the harness and fixed:** a reopened session left `BtnSend` disabled
      (XAML default; only the live-send path enabled it) so follow-ups were impossible — the
      reopen branch now calls `SetStreamingUi(false)`. Also fixed: `HistoryWindow` set its
      "Deleted …" status before `Refresh()` overwrote it.
    - Build clean (0 warn/0 err); app RUN after the final build — window alive 12 s.

- **2026-12-06** — **Build step 11 done.** Tray icon + notifications.
  - `tools/make-app-icon.ps1` (pwsh + System.Drawing, committed for provenance) generates
    `src/DebugContextBuilder/Assets/app.ico`: dark #1E1E1E rounded square, accent #2D7DD2 border,
    white Consolas `{}`; multi-size ICO (16/24/32/48/64) with PNG entries. The .ico is committed;
    re-run the script to regenerate.
  - csproj: `UseWindowsForms` + `ApplicationIcon` + the icon as `EmbeddedResource` (loaded from
    the manifest at runtime so it survives single-file publish). WinForms' implicit global usings
    collide with WPF (`Application`, `KeyEventArgs`, `Brush`, `FontFamily` …) — removed with
    `<Using Remove="System.Windows.Forms" />` and `<Using Remove="System.Drawing" />`; TrayService
    adds `using System.Windows.Forms;` explicitly.
  - `Services/TrayService` (singleton, like Settings/HistoryService): WinForms `NotifyIcon` with
    ContextMenuStrip **Open / Settings… / Exit**, double-click = Open. Every balloon is logged as
    `Notification shown: …` (the E2E hook). `IsExiting` flag lets MainWindow.Closing allow a real
    close during tray Exit; `Dispose()` from App.OnExit. Icon load falls back to
    `SystemIcons.Application` — a cosmetic failure never crashes the app. Open/Settings find the
    existing MainWindow (or create one when started with `--settings`) and bring it to front with a
    Topmost blip before showing secondary windows.
  - MainWindow: closing the window now **hides it to the tray** instead of exiting (cancel
    `Closing`, `Hide()`, ~2 s balloon) — the hotkey is registered on the window's HWND so
    Ctrl+Shift+D keeps working while hidden. Hotkey while hidden captures FIRST (showing the
    window first would steal the selection), then re-shows via `ShowFromTray()`. If tray creation
    failed, closing behaves normally (never hidden somewhere unreachable). Tray Exit →
    `IsExiting = true` → `Application.Shutdown()`.
  - ChatWindow notifications (only when the chat window is NOT active/visible —
    `ShowNotificationWhenDistracted`): "Answer ready" after a completed turn, "Local AI server
    unreachable" on `LlmServerUnavailableException`, "Chat request failed" on generic errors,
    "History save failed" when `PersistSession` throws.
  - Tests: unchanged, **173/173** pass (tray code is Win32/UI glue; pure logic untouched).
  - **Verified end-to-end (harness `tray-e2e-test.ps1`, fake SSE server on 18234, real
    history.db moved aside/restored):**
    - Phase 1: "Tray icon created" logged; Alt+F4 → process ALIVE, window not visible,
      "Main window hidden to the tray" + balloon logged. PASS.
    - Phase 2: hotkey while hidden → capture succeeds AND "Main window shown (was hidden in the
      tray)." logged, window visible again. PASS (capture flaked on attempt 1 as usual, passed on
      attempt 2 — known Notepad quirk).
    - Phase 3: answer completes with Notepad in the foreground (chat NOT active) → exactly one
      "Notification shown: Answer ready …" line + session saved. PASS.
    - Phase 4 (best effort, tray right-click → Exit): NOT verified by UIA. Diagnostics
      (`tray-diag*.ps1`) show the Win11 taskbar hides new tray icons behind the "Show Hidden
      Icons" chevron, and a synthetic `SendInput` click on the chevron does not open the overflow
      flyout (no flyout window appears in `EnumWindows` afterwards), so the icon is unreachable
      for automation. **Owner must click tray → Exit manually at review** to confirm shutdown.
      Everything else (menu contents, IsExiting path) is straightforward code reviewed above.
    - Build clean (0 warn/0 err); app RUN after the build — window alive 12 s with the tray icon
      loaded from the embedded resource.
  - Out of scope for step 11 (documented): no settings toggle for notifications; no
    single-instance guard (a second instance would fight over the hotkey — RegisterHotKey simply
    fails for the second one, which MainWindow already reports in the status line).

- **2026-12-06** — **Build step 12 done — ALL 12 STEPS COMPLETE.** Polish, single-file
  publish, desktop shortcut.
  - Polish pass: no TODO/FIXME markers anywhere in `src/`; UI already matches the AGENTS.md
    "Done means" list. Only addition: `tools/make-desktop-shortcut.ps1` (committed for
    provenance, same pattern as `make-app-icon.ps1`) — creates/refreshes
    `Desktop\Debug Context Builder.lnk` via `WScript.Shell` COM (works fine in pwsh 7),
    target = `publish\DebugContextBuilder.exe`, working directory = `publish\`, icon taken
    from the exe, and it re-reads the .lnk afterwards to verify the target.
  - Release build clean (0 warn/0 err); `dotnet test` **173/173**; run-check on the Release
    build: window open, alive 12 s.
  - `dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
    -o publish` → `publish\DebugContextBuilder.exe` (157 MB single file) plus the native
    sidecars WPF cannot bundle into the exe (`D3DCompiler_47_cor3.dll`,
    `wpfgfx_cor3.dll`, `PresentationNative_cor3.dll`, `PenImc_cor3.dll`,
    `vcruntime140_cor3.dll`, `e_sqlite3.dll`). This is the expected single-file WPF layout:
    one exe + a handful of native DLLs in the same folder — the folder is the deliverable.
  - **Verified:** run-check on the PUBLISHED exe (window open, alive 12 s, log shows "Tray
    icon loaded from embedded resource" — manifest resource loading survives single-file
    publish — and "Hotkey Ctrl+Shift+D registered"); then launched via the actual desktop
    shortcut (`Invoke-Item` on the .lnk): process alive from
    `…\publish\DebugContextBuilder.exe`, window visible. PASS.
  - `publish/`, `bin/`, `obj/` confirmed git-ignored (`git check-ignore`); only the tools
    script was committed.
- **2026-12-07 — Start hidden in tray (owner request after step 12).** The app now starts
  minimized to the system tray by default — no window on screen when launched from the startup
  folder at login. New `AppSettings.StartMinimizedToTray` (default `true`), checkbox in the
  Settings window ("Start minimized to the tray"), effective from the next start.
  - Implementation (`App.OnStartup`): the window is still created and `Show()`n once with
    `WindowState.Minimized` — a minimized window never paints on screen, but the HWND exists,
    so `SourceInitialized` fires and the Ctrl+Shift+D hotkey registers — then `Hide()` is
    called. The resulting state is identical to the step-11 hide-to-tray, so `ShowFromTray`,
    the capture-then-show flow and the tray **Open** all work unchanged. Guarded by
    `TrayService.IsTrayAvailable` (the app is never hidden somewhere unreachable) and skipped
    for the `--settings` flag.
  - Tests: **176/176** (3 new in `SettingsStoreTests`: default is true, round-trips false, and
    an older settings.json without the key keeps the C# default).
  - **Verified** with a new harness (`%TEMP%\opencode\run-check-hidden.ps1`) on BOTH the dev
    build and the republished `publish\` exe: log shows "Started hidden in the tray", process
    alive, zero top-level windows via UIA, and Ctrl+Shift+D dispatched while hidden (log line).
    Settings window renders the checkbox, checked by default (UIA toggle state). With
    `startMinimizedToTray: false` hand-written, the original run-check passes (window opens).
  - Republished `publish\` — the startup-folder shortcut
    (`...\Start Menu\Programs\Startup\Debug Context Builder.lnk`) targets
    `publish\DebugContextBuilder.exe` (verified via `WScript.Shell`), so next login picks the
    new behaviour up automatically.
  - Docs: `USER-MANUAL.md` sections 2, 6 and 8 updated (incl. how to autostart via
    `shell:startup`); PDF regenerated.
  - Harness lesson: the first attempt failed on a fixed 12 s sleep — a first launch of a
    freshly built exe can take ~7–15 s (Defender scan) before the tray/hotkey log lines appear.
    The harness now polls `app.log` for NEW bytes only (avoids matching old runs' lines too).

## In progress

- Nothing. All 12 build steps of `AGENTS.md` are complete, verified and pushed.

## Next

- Owner review / acceptance. Remaining manual checks for the owner:
  1. Right-click the tray icon → **Exit** (Windows 11 hides new tray icons behind the
     "Show Hidden Icons" chevron; synthetic input cannot open that flyout — see known
     problems below).
  2. Real-world use: highlight an error → Ctrl+Shift+D → "Ask local AI" against the real
     (slow, shared) llama-server on 8080.
  3. Optional: tag `v0.1.0` once the owner confirms (never done automatically).
  4. Log off / reboot once: the app should come up with NO window — only the tray icon — and
     Ctrl+Shift+D should work immediately.
- Possible future polish (explicitly out of scope so far): settings toggle for
  notifications, single-instance guard, configurable hotkey, installer.

## Known problems / decisions

- First attempt (`_old-attempt-2026-12-05/`) compiled but crashed on startup: `'AccentColor'
  resource not found` in XAML. Fix: define every `StaticResource` key in `App.xaml` FIRST and
  always RUN the app after each change — compiling proves nothing.
- The archive folder is git-ignored (kept locally for reference only).
- Do NOT touch the llama-server on port 8080; it is shared.
- .NET SDK installed: 10.0.404 (use this).
- Owner decision 2026-12-05: window should minimize to tray when not in use (full tray in
  step 11; until then, normal window with taskbar minimize is fine).
- Owner request 2026-12-07: at Windows login (startup folder) the app must start hidden in the
  tray. Default `StartMinimizedToTray = true`; uncheck in Settings to restore window-on-start.
  "Start hidden" must still CREATE the window (the hotkey lives on its HWND) — show minimized,
  then hide; never skip window creation or the hotkey dies.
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
- Capture/hotkey test harnesses are flaky if a previous run left a Notepad or app instance alive
  or a stale `app.log`: always `Stop-Process` both and delete the log before a fresh run, and
  confirm `GetForegroundWindow() -eq $notepad.MainWindowHandle` right before sending Ctrl+A. A
  failed first attempt at step 5 was leftover state, not a code regression (the step-3 harness
  captured fine against the same build).
- `EventRecord.FormatMessage()` does NOT exist in `System.Diagnostics.EventLog` 11.0.0 (any TFM)
  — the managed API is **`FormatDescription()`** ("FormatMessage" is the Win32 name, only present
  internally as `Kernel32.FormatMessage`). Verified by assembly reflection + compiler; don't
  "fix" it back.
- Some events genuinely have no message resource (e.g. `VBScriptDeprecationAlert` ID 4096 —
  `Get-WinEvent` shows an empty message too). The formatter renders "(no message)"; that is
  correct, not a formatting bug.
- The 30-minute window lives in `EventLogService.Window`; `EventLogFormatter.FormatSection`'s
  default text "last 30 minutes" describes the same window and must be kept in sync by hand.
- **WPF `Dispatcher.BeginInvoke` ordering trap (step 9):** a queued UI lambda can run AFTER the
  `await` that started it has completed. Never let streaming callbacks write final-state UI
  ("Done…") unconditionally — use a generation counter and drop stale lambdas (see
  `ChatWindow._streamGeneration`).
- **UIA harness quirks (step 9):** `RootElement.FindFirst` and Win32 `FindWindow` both failed to
  locate the Chat window; reliable approach is `EnumWindows` title match +
  `AutomationElement.FromHandle`. WPF `Expander` surfaces as UIA ControlType **Group** (not
  Expander) — match by name prefix. PowerShell 7 needs `[IntPtr]::Zero`, not `IntPtr::Zero`.
  Console output rendered `…`/`—` as `.`/`-` — a codepage artifact of the dump script only;
  the source files and app text are correct Unicode (verify against source/log, not console).
- Packaged Notepad intermittently ignores the first injected Ctrl+A/Ctrl+C after launch; the
  step-9 harness retries the capture up to 3 times before failing (Phase B hit this once —
  harness flake, not an app bug).
- Step 9 E2E must never test destructively against the shared llama-server on 8080: the harness
  uses a local fake SSE server (`fake-llm-server.ps1`, ~8 s per response, deterministic
  reasoning/answer split) and a dead port for the "server not running" path.
- **Step 10 UIA lessons:** top-level `RootElement.FindAll` misses the WPF History window (same
  quirk as step 9's chat window) — find it with `EnumWindows` title match + `FromHandle`.
  ListView rows surface as ControlType **DataItem** and their UIA Name is the row object's
  `ToString()` (cosmetic; the GridView cells render the real fields). `GridViewColumn` has NO
  `DisplayMemberPath` (compiler error MC3072) — use `GridViewColumn.CellTemplate` bindings.
- **Step 10 harness lessons:** the phase-cleanup helper must NOT kill the fake SSE server
  (phases 2–3 still need it; kill it only in `finally`); after `Stop-Process` give the OS ~2 s
  before deleting `history.db` (handle release race); the app's own `history.db` must be moved
  aside before the test and restored afterwards so the user's real history survives.
- Reopened chat sessions must explicitly enable the send button: `BtnSend` ships disabled in
  XAML and only the live-send path (`SetStreamingUi`) enables it — a fresh reopen path that
  forgets this silently makes follow-ups impossible (found by the step-10 harness).
- **Step 11 Win11 tray lessons:** new NotifyIcon icons land in the taskbar overflow behind the
  "Show Hidden Icons" chevron, and a synthetic `SendInput` click on that chevron does NOT open
  the overflow flyout (verified with `EnumWindows` — no flyout window appears). UIA can therefore
  not right-click our tray icon; tray Exit must be verified by a human click. The app-side tray
  behavior itself (create, hide-to-tray, re-show, balloons) is fully harness-verified.
- `UseWindowsForms` in a WPF project pulls in implicit global usings for `System.Windows.Forms`
  AND `System.Drawing`, which collide with WPF types (`Application`, `KeyEventArgs`, `Brush`,
  `FontFamily` → CS0104). Fix: `<Using Remove="…"/>` for both; add explicit usings only where
  needed (TrayService).