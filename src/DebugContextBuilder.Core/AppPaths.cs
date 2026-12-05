namespace DebugContextBuilder.Core;

/// <summary>
/// Pure path helpers for all local app state. Everything lives under
/// %LOCALAPPDATA%\DebugContextBuilder\. No secrets are ever stored here.
/// </summary>
public static class AppPaths
{
    public const string AppFolderName = "DebugContextBuilder";

    /// <summary>Root folder: %LOCALAPPDATA%\DebugContextBuilder</summary>
    public static string GetAppDataRoot()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, AppFolderName);
    }

    public static string GetLogDirectory() => Path.Combine(GetAppDataRoot(), "logs");

    public static string GetLogFile() => Path.Combine(GetLogDirectory(), "app.log");

    public static string GetSettingsFile() => Path.Combine(GetAppDataRoot(), "settings.json");

    public static string GetHistoryFile() => Path.Combine(GetAppDataRoot(), "history.db");
}