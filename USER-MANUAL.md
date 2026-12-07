# Debug Context Builder — User Manual

A small Windows tool that turns a highlighted error into a ready-to-use debugging prompt,
with automatic context, and optionally streams an answer from your **local** AI model.

Read this before your first run — it covers everything the app does, in the order you'll meet it.

---

## 1. What this app is

Debug Context Builder watches for one key combination: **Ctrl+Shift+D**.

When you highlight an error anywhere (Notepad, VS Code, a terminal, a crash dialog) and press
Ctrl+Shift+D, the app:

1. **Captures** the highlighted text (it copies it for you, then puts your clipboard back).
2. **Adds context automatically**:
   - recent Windows Event Viewer errors/warnings (last 30 minutes),
   - the file currently open in VS Code (contents centred on the error's line, when known),
   - basic system information (OS, .NET version, CPU, memory, disk space).
3. **Builds one structured debugging prompt** from all of that.
4. Lets you either **copy the prompt** to the clipboard (to paste anywhere — ChatGPT, a
   colleague, a forum), or **send it to your local AI** and watch the answer stream in.

### What it is NOT

- **Prompt-only.** It never runs, applies, or auto-executes any fix. It only builds prompts
  and shows answers. You are always in control of what happens next.
- **Not cloud-connected.** No telemetry, no API keys, no accounts. The only network call it
  ever makes is to *your own* local llama.cpp server on your own machine
  (default `http://127.0.0.1:8080/v1`). With the server off, everything except the "Ask local
  AI" button still works.
- **Not secret-safe by accident.** The system-info section deliberately excludes environment
  variable values, usernames, and tokens. What *is* included in the prompt is exactly what you
  highlighted plus the context sections above — review the Prompt tab any time before copying.

---

## 2. Quick start (first run)

1. **Start your local LLM server** (only needed for the "Ask local AI" feature — skip if you
   just want prompts to copy). It must be an OpenAI-compatible server; the app expects
   `http://127.0.0.1:8080/v1` with model `qwen4-35b-a3b` by default. Change either in Settings.
2. **Launch the app** — double-click the desktop shortcut **Debug Context Builder**
   (or `publish\DebugContextBuilder.exe`). By default the app now **starts hidden in the
   system tray** — no window appears (that's what you want when it is launched from the
   Windows startup folder at login). A tray icon appears in the system tray (on Windows 11
   it may hide behind the **Show Hidden Icons** chevron — the `^` arrow at the right of the
   taskbar). Show the window any time via **Ctrl+Shift+D** or the tray menu's **Open**.
   To get the old behaviour (window opens on every start), uncheck
   *"Start minimized to the tray"* in Settings (section 6).
3. **Highlight some error text** in any app.
4. **Press Ctrl+Shift+D.** The window comes forward and the status line tells you what happened:
   how many characters were captured, how many event-log entries were included, whether the
   error text was truncated, and finally *"Prompt ready — copy it below."*
5. **Use the prompt**: click **Copy prompt** (clipboard), or **Ask local AI** (streams an
   answer in a chat window).

That's the whole loop. Everything else in this manual is detail.

---

## 3. The main window

The window has two tabs and a bottom bar.

- **Prompt tab** — the built prompt, exactly as it will be copied or sent. Read-only. This is
  your chance to sanity-check what the AI will see.
- **Captured text tab** — the raw text you highlighted, before any parsing or context.
- **Status line** (bottom left) — narrates every step: *"Capturing selection…"*,
  *"Building prompt (reading recent event log entries)…"*, *"Building prompt (looking for the
  VS Code window)…"*, *"Building prompt (collecting system info)…"*, then the summary. If the
  hotkey could not be registered it says so here (*"another app may already own it"*).
- **Buttons** (bottom right):
  - **Copy prompt** — copies the Prompt tab to the clipboard. Enabled after a capture.
    Works with no LLM server running.
  - **Ask local AI** — opens the chat window and sends the prompt to your local model.
  - **History…** — opens the History window (see section 7).
  - **Settings…** — opens Settings (see section 6).

If you highlight nothing (or the source app doesn't respond to Ctrl+C), the status line says
*"No text was copied. Select some text, then press Ctrl+Shift+D."* — just select the text and
try again.

---

## 4. What goes into the prompt

The built prompt is self-contained (it works pasted into any chat, without the app). In order:

1. **Instruction** — tells the model to explain the likely cause and give step-by-step fix
   instructions, and that it cannot run or apply anything itself.
2. **## Detected error** — the app's best guess at the language (C#, Python, JavaScript,
   PowerShell, or generic), plus error type, message, and file:line location when it could
   find them. This is heuristic — wrong guesses are harmless, the raw text is below anyway.
3. **## Stack trace** — the individual stack frames, if the text looked like a stack trace.
4. **## Error text** — your highlighted text, verbatim, truncated to the **Max log / error
   chars** setting (default 4,000). If it was cut, the prompt says so plainly
   (*"[… error text truncated: showing first 4000 of 12345 characters …]"*) and the status
   line mentions it too.
5. **## Recent Windows events** — Error/Warning entries from the Application and System event
   logs of the last 30 minutes, deduplicated and capped. If none were found, the section says
   so. Events that genuinely have no message text render as "(no message)" — that's real, not
   a bug.
6. **## Active VS Code file** — only when a VS Code window was found: the open file's contents,
   centred on the error's line when the error points at that file, within the **Max code
   chars** setting (default 4,000).
7. **## System information** — OS version, .NET runtime version, CPU count, memory, system
   disk space. Never environment variable values, usernames, or tokens.
8. **Closing question** — *"Based on the above, what is the most likely cause and how do I
   fix it?"*

Truncation is always visible: in the prompt itself and in the status line. Nothing is silently
dropped.

---

## 5. Asking the local AI (chat window)

Click **Ask local AI** after a capture. The chat window ("Ask the local AI") opens:

- The prompt is sent immediately; the status shows **"Thinking…"**.
- The answer **streams in live** as the model produces it.
- Reasoning-capable models return a separate *reasoning* stream. It appears in a collapsed
  section labelled **"Reasoning (hidden — click to expand)"** — expand it if you're curious;
  the answer is what's shown normally. Reasoning is **never sent back** to the model on
  follow-ups (it would bloat the prompt).
- **Cancel** appears while a request is in flight and stops it cleanly.
- **Follow-up questions**: type in the box at the bottom and press **Send** (or **Ctrl+Enter**).
  The full conversation (your messages + the answers) is sent as context; only one request runs
  at a time.
- **Timeout** is 15 minutes by default (the local model is slow — ~20–25 tokens/second, and a
  reasoning reply can take minutes). Adjust in Settings.
- **Server not running?** You get a clear message in the chat window, and **Copy prompt** in the
  main window still works — paste the prompt into any chat you like. The copy path never needs
  the LLM at all.
- **Notifications**: if you're not looking at the chat window when the answer finishes (or when
  a chat fails, or the server is unreachable), a balloon notification tells you. No need to
  babysit the window.

Every completed conversation is saved to History automatically (section 7).

---

## 6. Settings

Open with **Settings…** (main window or tray menu). Five fields and one checkbox, then
**Save** or **Cancel**:

- **Server base URL** — the OpenAI-compatible endpoint of your local server.
  Default: `http://127.0.0.1:8080/v1`. The app POSTs to `<base URL>/chat/completions`.
- **Model** — the model name the server serves. Default: `qwen4-35b-a3b`.
- **Max log / error chars** — how much highlighted text (and the system-info section) may
  occupy in the prompt. Default: 4,000. Minimum enforced: 100.
- **Max code chars** — how much VS Code file content may occupy. Default: 4,000.
  Minimum enforced: 100.
- **Request timeout (min)** — LLM request timeout. Default: 15. Minimum enforced: 1.
- **Start minimized to the tray** (checkbox) — when checked (the default), the app starts
  hidden in the tray with no window on screen: **Ctrl+Shift+D** and the tray icon still work,
  and the window appears as soon as you use either. Uncheck it if you prefer the window to
  open on every start. This one only takes effect the **next time the app starts**.
  (It is also skipped automatically if the tray icon could not be created, so the app is
  never hidden somewhere you can't reach.)

Settings persist as JSON in `%LOCALAPPDATA%\DebugContextBuilder\settings.json`. Changes saved
through the Settings window take effect immediately (no restart needed). If you ever hand-edit
the JSON file yourself, restart the app so it picks the changes up. Nonsense values (blank URL,
0 chars) are clamped back to safe defaults — the app keeps working no matter what gets typed in.

There is also a `--settings` command-line flag that opens the app straight into the Settings
window; normal use doesn't need it.

---

## 7. History

Click **History…** to open the History window.

- Every **completed chat is saved automatically** — no manual "save".
- The list shows each session's title (derived from the error message), message count, and
  last-updated time.
- **Open** reopens a session with its full conversation — including the collapsed reasoning —
  and you can continue it with follow-ups.
- **Delete** removes a session.

Storage is a SQLite database at `%LOCALAPPDATA%\DebugContextBuilder\history.db`. It survives
restarts. If the database ever becomes unreadable, the app degrades gracefully (history
features stop working, everything else keeps running) and logs the problem — it never crashes
because of it.

---

## 8. Tray behaviour and notifications

- **Closing the main window does not exit the app** — it hides to the system tray, and
  **Ctrl+Shift+D keeps working from anywhere** (that's the point). A balloon confirms:
  *"Still running in the tray."*
- **Starting the app** (desktop shortcut, startup folder at login) follows the
  **"Start minimized to the tray"** setting (default: on) — the app comes up with no window,
  only the tray icon. The hotkey works immediately. See section 6.
- **To run the app at Windows login**: press `Win+R`, type `shell:startup`, Enter, and drop a
  shortcut to `publish\DebugContextBuilder.exe` into that folder. With the default setting it
  starts hidden in the tray — no window steals your screen at login.
- **Pressing the hotkey while hidden** captures your selection *first* (showing the window
  first would steal it), then brings the window back.
- **Tray menu** (right-click the icon): **Open**, **Settings…**, **Exit**.
  Double-click the icon = Open. **Exit** is the only way to actually quit.
- On Windows 11, new tray icons often land in the **overflow** — click the `^` chevron on the
  taskbar first if you don't see the icon.
- **Balloon notifications** appear (only when you're not already looking at the relevant
  window): app hidden in tray, answer ready, local AI server unreachable, chat request failed,
  history save failed.

---

## 9. Where everything lives

All app data is under `%LOCALAPPDATA%\DebugContextBuilder\`:

- `settings.json` — your settings (section 6).
- `history.db` — chat history (section 7).
- `logs\app.log` — a running log: startup, hotkey registration, every capture, every prompt
  build, every notification, every error. **This is the first place to look when something
  seems wrong.**

The app itself is the `publish\` folder: one `DebugContextBuilder.exe` (self-contained — you
do NOT need .NET installed) plus a handful of native DLLs it needs beside it. The desktop
shortcut points at the exe.

If the app ever crashes, it writes the full exception to `app.log` **and** shows a message box
— it never closes silently.

---

## 10. How it works (the short version)

When you press Ctrl+Shift+D:

1. The app **saves your current clipboard**, simulates **Ctrl+C** with the real Windows input
   API (`SendInput`), waits briefly, reads the clipboard, then **restores your clipboard**.
   Your previous clipboard content is never lost.
2. The captured text is **parsed** (heuristic, never throws): language, error type, message,
   file:line, stack frames.
3. Context is gathered in parallel-ish steps (you'll see each in the status line): Event
   Viewer (Application + System, Error/Warning, 30 min, deduplicated), the VS Code window's
   active file, and secret-free system info.
4. Everything is assembled into the structured prompt (section 4), truncated per your settings,
   with visible notes wherever anything was cut.
5. From there it's your choice: **Copy prompt** (clipboard, no server needed) or **Ask local
   AI** (streamed from your local llama.cpp server via plain HTTP — the app talks to the
   OpenAI-compatible `/chat/completions` endpoint directly; no SDKs, no cloud).

The hotkey is a real Windows global hotkey (`RegisterHotKey`), which is why it works even when
the app is hidden in the tray, and why only one instance can own it.

---

## 11. Troubleshooting

- **Ctrl+Shift+D does nothing.**
  Check the status line at startup: if it says the hotkey could not be registered, another app
  already owns Ctrl+Shift+D — close that app or change this one's hotkey (currently fixed;
  configurable hotkey is a future feature). Also make sure the app is running — hidden in the
  tray still counts as running (look for the icon behind the `^` chevron).

- **"No text was copied."**
  Nothing was selected, or the source app doesn't put text on the clipboard for Ctrl+C (rare —
  some terminal configurations need Right-click or Enter instead of Ctrl+C). Select the error
  text properly and press Ctrl+Shift+D again.

- **"Ask local AI" says the server is unreachable.**
  Your llama.cpp server isn't running on the configured port, or Settings has a wrong base
  URL. Start the server (or fix Settings), then try again — or just use **Copy prompt**; that
  path works with no server at all.

- **The answer takes ages.**
  Expected. The local model runs at roughly 20–25 tokens/second and reasoning replies can take
  minutes. The answer streams in as it's produced, so you can read along; **Cancel** stops it
  if you've had enough. Raise **Request timeout (min)** in Settings if long answers get cut off.

- **The tray icon isn't visible.**
  Windows 11 hides new icons in the overflow — click the **`^` chevron** at the right of the
  taskbar. To exit, use the tray menu's **Exit** (double-clicking the icon only opens the
  window).

- **A second copy of the app won't take the hotkey.**
  By design there's no multi-instance support; the first instance keeps the hotkey and the
  second reports it in the status line. Close the extra copy.

- **History disappeared or won't open.**
  Look at `logs\app.log` — a corrupt or locked `history.db` is handled gracefully (the rest of
  the app keeps working). Deleting `history.db` starts fresh (all past chats are lost).

- **Something weird happened / it crashed.**
  Two guarantees: you saw a message box, and `logs\app.log` has the full exception with a
  timestamp. That log is the first thing to read (or to attach when reporting a problem).

- **I want to reset everything.**
  Close the app (tray → Exit), then delete the folder
  `%LOCALAPPDATA%\DebugContextBuilder\` — settings, history, and logs all go with it. The app
  recreates defaults on next start.

---

## 12. Known limitations

Worth knowing up front; none of these are bugs, they're boundaries:

- **VS Code detection is title-based.** It finds the VS Code window and the file named in its
  title bar. Unusual window-title setups can defeat it; the prompt simply omits the code
  section then.
- **Event log window is fixed at 30 minutes** (Error/Warning, Application + System). Not
  configurable yet.
- **Hotkey is fixed at Ctrl+Shift+D** (configurable later, per the project plan).
- **One instance at a time** (no multi-instance guard; the hotkey belongs to the first).
- **No toggle for notifications** yet — they either happen or the relevant window is focused.
- **The error parser is heuristic.** C#, Python, JavaScript, PowerShell, and generic text are
  recognised; unusual formats fall back to "generic", which still produces a fine prompt
  (the raw text is always included verbatim).
- **The 157 MB exe is big** because it bundles the whole .NET runtime (you don't need .NET
  installed) plus WPF's native pieces. That's the price of "double-click and it runs".

---

## 13. Rebuilding from source (optional)

If you ever want to build it yourself rather than use `publish\`:

```powershell
dotnet build                                   # debug build
dotnet test                                    # 173 unit tests
dotnet publish src\DebugContextBuilder\DebugContextBuilder.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -o publish         # the deliverable
pwsh -File tools\make-desktop-shortcut.ps1     # recreate the desktop shortcut
```

Requires the .NET 10 SDK and PowerShell 7. Full project notes (architecture, decisions, test
harnesses) are in `NOTES.md`; the specification is `AGENTS.md`.