using DebugContextBuilder.Core;

namespace DebugContextBuilder.Services;

/// <summary>
/// App-facing wrapper around <see cref="SettingsStore"/>. Holds the current settings in
/// memory, loads them once at startup, and persists changes to the JSON file.
/// The path is injectable for future tests; the singleton uses the real app-data path.
/// </summary>
public class SettingsService
{
    public static SettingsService Instance { get; } = new();

    private readonly string _path;

    public AppSettings Current { get; private set; }

    public SettingsService()
        : this(AppPaths.GetSettingsFile())
    {
    }

    public SettingsService(string path)
    {
        _path = path;
        Current = SettingsStore.Load(_path);
        AppLogger.Info($"Settings loaded from {_path} (server={Current.ServerBaseUrl}, model={Current.Model}).");
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        SettingsStore.Save(_path, settings.Sanitized());
        Current = settings.Sanitized();
        AppLogger.Info($"Settings saved (server={Current.ServerBaseUrl}, model={Current.Model}).");
    }
}