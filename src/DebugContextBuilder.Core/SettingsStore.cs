using System.Text.Json;

namespace DebugContextBuilder.Core;

/// <summary>
/// Loads and saves <see cref="AppSettings"/> as indented JSON at an explicit path.
/// The path is a parameter (not hard-coded) so tests can use a temp file.
/// Loading is forgiving: a missing or corrupt file yields defaults rather than throwing.
/// </summary>
public static class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static AppSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return new AppSettings();
            }

            var json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json))
            {
                return new AppSettings();
            }

            var settings = JsonSerializer.Deserialize<AppSettings>(json, Options);
            return (settings ?? new AppSettings()).Sanitized();
        }
        catch
        {
            // Corrupt or unreadable file: fall back to defaults, never throw.
            return new AppSettings();
        }
    }

    public static void Save(string path, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(settings.Sanitized(), Options);
        File.WriteAllText(path, json);
    }
}