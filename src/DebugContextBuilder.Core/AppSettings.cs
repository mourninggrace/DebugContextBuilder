namespace DebugContextBuilder.Core;

/// <summary>
/// User-editable application settings, persisted as JSON under
/// %LOCALAPPDATA%\DebugContextBuilder\settings.json. Defaults match AGENTS.md.
/// No secrets are stored here.
/// </summary>
public class AppSettings
{
    /// <summary>OpenAI-compatible base URL of the local llama.cpp server.</summary>
    public string ServerBaseUrl { get; set; } = "http://127.0.0.1:8080/v1";

    /// <summary>Model name served by the local server.</summary>
    public string Model { get; set; } = "qwen4-35b-a3b";

    /// <summary>Max characters of captured log/error text kept in the prompt.</summary>
    public int MaxLogChars { get; set; } = 4000;

    /// <summary>Max characters of source code (e.g. VS Code file) kept in the prompt.</summary>
    public int MaxCodeChars { get; set; } = 4000;

    /// <summary>Request timeout for the local LLM in minutes (it can be slow).</summary>
    public int RequestTimeoutMinutes { get; set; } = 15;

    /// <summary>
    /// Start hidden in the system tray instead of showing the window — what the user wants
    /// when the app is launched from the Windows startup folder at login. The window is still
    /// created (so the Ctrl+Shift+D hotkey registers on its handle); it is just hidden.
    /// Only honoured when the tray icon could be created, so the app is never unreachable.
    /// </summary>
    public bool StartMinimizedToTray { get; set; } = true;

    /// <summary>Clamps nonsense values so the rest of the app can trust these.</summary>
    public AppSettings Sanitized()
    {
        if (string.IsNullOrWhiteSpace(ServerBaseUrl)) ServerBaseUrl = "http://127.0.0.1:8080/v1";
        if (string.IsNullOrWhiteSpace(Model)) Model = "qwen4-35b-a3b";
        if (MaxLogChars < 100) MaxLogChars = 100;
        if (MaxCodeChars < 100) MaxCodeChars = 100;
        if (RequestTimeoutMinutes < 1) RequestTimeoutMinutes = 1;
        return this;
    }
}