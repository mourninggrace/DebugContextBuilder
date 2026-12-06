using DebugContextBuilder.Core;

namespace DebugContextBuilder.Services;

/// <summary>
/// App-facing wrapper around <see cref="HistoryStore"/> (step 10). Same singleton pattern as
/// <see cref="SettingsService"/>: the store is created once against
/// %LOCALAPPDATA%\DebugContextBuilder\history.db (path injectable for tests). Chat windows
/// save and load sessions through it.
/// </summary>
public sealed class HistoryService
{
    public static HistoryService Instance { get; } = new();

    public HistoryStore Store { get; }

    public HistoryService()
        : this(AppPaths.GetHistoryFile())
    {
    }

    public HistoryService(string path)
    {
        Store = new HistoryStore(path);
        AppLogger.Info($"History database ready at {path}.");
    }
}