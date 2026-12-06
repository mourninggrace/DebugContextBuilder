# AGENTS.md - Debug Context Builder

Read this whole file at the start of every session. It is the source of truth.
Work on THIS app only. Do not start any other app.

## What the app is
A small Windows desktop utility. The user highlights error text in any app and presses
**Ctrl+Shift+D**. The app captures the selected text, adds helpful context (recent Windows
Event Viewer errors, the active VS Code file, basic system info), builds one structured prompt,
and either copies it to the clipboard or sends it to the user's LOCAL LLM and shows the answer.

Prompt-only: the app NEVER runs, applies or auto-executes fixes. It only builds prompts and shows answers.

## Hard requirements
- Stack: C# on .NET 10, **WPF** (not WinUI 3, no MSIX, no installer).
- **Standalone**: ships as a folder or single exe the user double-clicks. Publish with
  `dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish`.
- LLM = the user's local llama.cpp server, **OpenAI-compatible HTTP API**:
  - Base URL `http://127.0.0.1:8080/v1`, endpoint `POST /chat/completions`
  - Model name `qwen4-35b-a3b`. No API key needed.
  - Call it with plain `HttpClient` + `System.Text.Json`. **Do NOT use the Anthropic or OpenAI SDKs.**
  - No cloud services, no telemetry, no API keys, no DPAPI/encryption needed.
  - Base URL and model are editable in Settings (stored in a JSON settings file).
- Global hotkey Ctrl+Shift+D via Win32 `RegisterHotKey` (configurable later, not in MVP).
- Local history in SQLite (`Microsoft.Data.Sqlite`) under `%LOCALAPPDATA%\DebugContextBuilder\`.
- Tray icon (NotifyIcon via `System.Windows.Forms` or a lightweight library) with Open / Settings / Exit.
- MVP scope: VS Code only for IDE detection. Windows Event Viewer (Application + System, Error/Warning, last 30 min).

## The local model is SLOW - design for it
- Only one request at a time. Generation is about 20-25 tokens/s; replies with reasoning can take minutes.
- Never block the UI thread. Use async/await, a visible "Thinking..." state, and a working **Cancel** button.
- Request timeout: 15 minutes. Stream the response (`"stream": true`, server-sent events) and show text as it arrives.
  The model returns `reasoning_content` separately from `content`: show reasoning in a collapsed section, the answer in the main view.
- Keep prompts small: truncate captured logs and code (default 4,000 chars each, configurable). Show the user what was truncated.
- Handle "server not running" gracefully: clear message plus a "Copy prompt instead" fallback. The copy-to-clipboard path must work with no LLM at all.

## Rules that prevent the failures seen in the first attempt
The first attempt compiled but **crashed on startup** (`'AccentColor' resource not found` in XAML),
and nobody ran it. Therefore:
1. **After every step: build, then RUN the app and confirm the window opens and stays open for 10 seconds.**
   Compiling is NOT proof that it works. Never report a step done without running it.
2. Every `StaticResource` / `DynamicResource` key must be defined in `App.xaml` before it is used. Prefer defining colors and brushes in `App.xaml` first.
3. Add global exception handlers (`DispatcherUnhandledException`, `AppDomain.UnhandledException`,
   `TaskScheduler.UnobservedTaskException`) that write to `%LOCALAPPDATA%\DebugContextBuilder\logs\app.log`
   and show a message box. The app must never close silently.
4. After every `dotnet publish`, launch the published exe and confirm it stays running. Do this before creating the desktop shortcut.
5. Make one small change at a time. If a step fails twice, STOP, write what you tried in `NOTES.md`, and ask the user.
6. Version control: the project lives in a **private** GitHub repo `mourninggrace/DebugContextBuilder`.
   Commit after every working step with a clear message (`feat:`/`fix:`/`docs:`/`test:`/`chore:`) and **push after every commit**.
   Never force-push, never make the repo public, never commit secrets, logs, databases or build output (`publish/`, `bin/`, `obj/`).
   Use the repo-local git identity (GitHub noreply email), never the user's personal email. Keep `README.md` and `NOTES.md` current.
   At the end of every session everything must be committed and pushed.
7. Write a few unit tests for the pure logic (error parsing, prompt building, truncation) and run `dotnet test`.

## Working agreement (prevents dead turns)
Earlier sessions ended with a reply that contained only thinking (about 12,000 tokens of source code drafted inside the reasoning) and no tool call, so the session silently went idle. Avoid that:
1. **Keep your thinking short.** Decide the approach in a few sentences, then act.
2. **Never draft whole source files, long code or full test files inside your thinking.** Write code directly with the write/edit tool.
3. **Every turn must end with a tool call or a visible message.** A turn that is only thinking is a failure. If you notice you have been reasoning for a long time, stop and make the tool call now.
4. **Keep going** through the steps you were given without waiting for permission. Stop only when you are truly blocked, a step has failed twice, or you reach a checkpoint set by the user.
5. **When you stop, start the message with `STOPPED:` and the reason in one line**, so the user can see at a glance why.
6. After finishing a step: verify it (build, run, test), update `NOTES.md`, commit and push, state what you verified, then continue to the next step unless it is a checkpoint.
## Build order (do one at a time, in order, run the app after each)
1. Project skeleton + App.xaml resources + empty main window + logging + crash handlers. RUN IT.
2. Settings (JSON file) + Settings window (server URL, model, truncation limits).
3. Clipboard + selected-text capture (simulate Ctrl+C with `SendInput`, save and restore the user's clipboard). Hotkey registration.
4. Error parser: detect error type, message, file:line, stack trace, language (C#, Python, JS, PowerShell, generic).
5. Prompt builder: structured template, fits within truncation limits, has a "copy to clipboard" action.
6. Event Viewer reader (`System.Diagnostics.Eventing.Reader`), last 30 min, deduplicated.
7. VS Code detector: find the VS Code window, read the file name from the window title, read that file (around the error line if known).
8. System info (OS version, .NET version, basic hardware, key env info). No secrets: never include environment variable values or tokens.
9. LLM client (streaming, cancel, timeout, reasoning/answer split) + Chat window with follow-up questions.
10. History (SQLite): save sessions, list, reopen, delete.
11. Tray icon + notifications.
12. Polish, README, then `dotnet publish` (single-file), verify it runs, and create the **desktop shortcut** `Debug Context Builder.lnk` pointing at the published exe.

## Environment notes
- Windows 11. Use **PowerShell 7** only: `C:\Users\strin\PowerShell\7\pwsh.exe` (never `powershell.exe`).
- Do NOT stop, restart or reconfigure the llama-server on port 8080. It is shared.
- Keep sessions short and focused. If the conversation gets long, summarize progress into `NOTES.md` and tell the user to start a new session.
- An earlier failed attempt is archived in `_old-attempt-2026-12-05/`. It can be read for ideas, but do not copy it blindly; it was never run successfully.

## Done means
Window opens; Ctrl+Shift+D captures highlighted text from Notepad and VS Code; the built prompt contains
the error, recent Event Viewer entries, the open VS Code file and system info; "Copy" works with the server off;
"Ask local AI" streams an answer from the server; history persists across restarts; the published exe runs
standalone and the desktop shortcut works.
