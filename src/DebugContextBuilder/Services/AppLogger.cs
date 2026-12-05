using System.IO;
using System.Text;
using DebugContextBuilder.Core;

namespace DebugContextBuilder.Services;

/// <summary>
/// Tiny thread-safe file logger writing to %LOCALAPPDATA%\DebugContextBuilder\logs\app.log.
/// Logging must never crash the app: all internal errors are swallowed.
/// </summary>
public static class AppLogger
{
    private static readonly object Sync = new();
    private static bool _initialized;

    public static void Initialize()
    {
        lock (Sync)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.GetLogDirectory());
                _initialized = true;
            }
            catch
            {
                // Never throw from logging setup.
            }
        }
    }

    public static void Info(string message) => Write("INFO", message);

    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex is null ? message : $"{message}{Environment.NewLine}{ex}");

    private static void Write(string level, string message)
    {
        try
        {
            lock (Sync)
            {
                if (!_initialized)
                {
                    Initialize();
                }

                var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}{Environment.NewLine}";
                File.AppendAllText(AppPaths.GetLogFile(), line, Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never take the app down.
        }
    }
}