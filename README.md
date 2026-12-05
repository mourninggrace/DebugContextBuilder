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

**Initial setup only** — repository scaffold (this README, `.gitignore`, `NOTES.md`, `AGENTS.md`).
The application code does not exist yet, so the build/publish commands above will start working
once build step 1 (project skeleton) lands. See `NOTES.md` for the exact state.