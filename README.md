# Debug Context Builder

A small standalone Windows desktop utility (C# / .NET 10 / WPF).

Highlight an error anywhere (Notepad, VS Code, a terminal), press **Ctrl+Shift+D**, and the app:

- captures the selected text,
- adds context (recent Windows Event Viewer errors, the open VS Code file, basic system info),
- builds one structured debugging prompt,
- copies it to the clipboard — or streams an answer from your **local** llama.cpp LLM
  (OpenAI-compatible API at `http://127.0.0.1:8080/v1`, model `qwen4-35b-a3b`).

**Prompt-only:** it never runs, applies or auto-executes fixes. No cloud services, no telemetry,
no API keys. Full spec: [`AGENTS.md`](AGENTS.md). Progress: [`NOTES.md`](NOTES.md).

## Build

```powershell
dotnet build
```

## Publish (single-file, self-contained)

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish
```

## Run

Double-click the published `DebugContextBuilder.exe` (or run it from the `publish/` folder).
Local history and logs live under `%LOCALAPPDATA%\DebugContextBuilder\`.

## Current status

Build steps 1–10 of `AGENTS.md` are done and running:

1. Project skeleton (3-project solution), `App.xaml` resources, logging, crash handlers.
2. JSON settings + Settings window (server URL, model, truncation limits, timeout).
3. Clipboard capture via `SendInput` Ctrl+C (save/restore) + global hotkey **Ctrl+Shift+D**
   (`RegisterHotKey`); captured text shown in the main window.
4. Error parser (pure Core logic): classifies C#, Python, JavaScript, PowerShell, or generic text
   and extracts error type, message, file:line, and stack trace.
5. Structured prompt builder (pure Core logic): turns the parsed error into a self-contained
   debugging prompt with truncation at the configured limit; the main window shows it in a Prompt
   tab with a **Copy prompt** button that works with the LLM server off.
6. Event Viewer reader: recent (last 30 min) Error/Warning entries from the Application and
   System logs, deduplicated and capped, included in the built prompt as a
   "Recent Windows events" section (pure formatting logic in Core, tested).
7. VS Code detector: finds the VS Code window, reads the open file's name from its title,
   resolves its full path (captured error's path first, then VS Code's workspace storage) and
   includes its contents in the prompt — centred on the error's line when the error points at
   that file — within the configured code-character limit.
8. System info: OS version, .NET runtime, CPU count, memory and system-disk space as a
   "System information" section in the prompt. Deliberately secret-free: no environment
   variable values, no usernames, no tokens.
9. **Ask local AI** chat window: streams the answer from the local llama.cpp server
   (server-sent events, plain `HttpClient` — no SDKs), shows the model's reasoning in a
   collapsed expander and the answer live as it arrives, with a working **Cancel** button,
   a 15-minute timeout, and follow-up questions (full history, reasoning excluded to keep
   prompts small). If the server is not running you get a clear message — and **Copy prompt**
   still works with no LLM at all.
10. **History** (SQLite, `Microsoft.Data.Sqlite`, under `%LOCALAPPDATA%\DebugContextBuilder\`):
    every completed chat is saved automatically; the **History…** button lists sessions
    (title from the error message, message count, last-updated), reopens one — full
    conversation including the collapsed reasoning — to continue it, and deletes sessions.
    History survives restarts; a broken history database degrades gracefully, never crashes.

Capture, hotkey, and the copy-to-clipboard path are verified end-to-end against Notepad and
VS Code; streaming chat was verified end-to-end against a local fake SSE server (streaming,
reasoning split, follow-ups, cancel, and the server-down fallback); history was verified
end-to-end across an app restart (save → list → reopen → continue → delete). The parser, prompt
builder, event/code/system-info formatting, stream parser, request builder and the SQLite store
are covered by unit tests (173 passing). Later steps (tray icon, publish + desktop shortcut) are
not built yet. See `NOTES.md` for the exact state and known problems.