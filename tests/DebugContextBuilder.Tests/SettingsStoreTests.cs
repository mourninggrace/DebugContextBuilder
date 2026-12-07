using DebugContextBuilder.Core;
using Xunit;

namespace DebugContextBuilder.Tests;

public class SettingsStoreTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _path;

    public SettingsStoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "dcb-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _path = Path.Combine(_tempDir, "settings.json");
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void Defaults_MatchAgentsMd()
    {
        var s = new AppSettings();
        Assert.Equal("http://127.0.0.1:8080/v1", s.ServerBaseUrl);
        Assert.Equal("qwen4-35b-a3b", s.Model);
        Assert.Equal(4000, s.MaxLogChars);
        Assert.Equal(4000, s.MaxCodeChars);
        Assert.Equal(15, s.RequestTimeoutMinutes);
    }

    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        var s = SettingsStore.Load(_path); // file does not exist
        Assert.Equal(new AppSettings().ServerBaseUrl, s.ServerBaseUrl);
        Assert.Equal(new AppSettings().Model, s.Model);
    }

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        var s = new AppSettings
        {
            ServerBaseUrl = "http://127.0.0.1:9999/v1",
            Model = "my-model",
            MaxLogChars = 1234,
            MaxCodeChars = 5678,
            RequestTimeoutMinutes = 3,
        };
        SettingsStore.Save(_path, s);
        var loaded = SettingsStore.Load(_path);
        Assert.Equal(s.ServerBaseUrl, loaded.ServerBaseUrl);
        Assert.Equal(s.Model, loaded.Model);
        Assert.Equal(1234, loaded.MaxLogChars);
        Assert.Equal(5678, loaded.MaxCodeChars);
        Assert.Equal(3, loaded.RequestTimeoutMinutes);
    }

    [Fact]
    public void Load_CorruptJson_ReturnsDefaults_NoThrow()
    {
        File.WriteAllText(_path, "{ this is not valid json ]]]");
        var s = SettingsStore.Load(_path);
        Assert.Equal("qwen4-35b-a3b", s.Model);
        Assert.Equal(4000, s.MaxLogChars);
    }

    [Fact]
    public void Load_EmptyFile_ReturnsDefaults()
    {
        File.WriteAllText(_path, "   ");
        var s = SettingsStore.Load(_path);
        Assert.Equal(4000, s.MaxLogChars);
    }

    [Fact]
    public void Sanitized_ClampsBadValues()
    {
        var s = new AppSettings
        {
            ServerBaseUrl = "  ",
            Model = "",
            MaxLogChars = 0,
            MaxCodeChars = -5,
            RequestTimeoutMinutes = 0,
        }.Sanitized();

        Assert.Equal("http://127.0.0.1:8080/v1", s.ServerBaseUrl);
        Assert.Equal("qwen4-35b-a3b", s.Model);
        Assert.Equal(100, s.MaxLogChars);
        Assert.Equal(100, s.MaxCodeChars);
        Assert.Equal(1, s.RequestTimeoutMinutes);
    }

    [Fact]
    public void Save_CreatesDirectory_IfMissing()
    {
        var nested = Path.Combine(_tempDir, "sub", "dir", "settings.json");
        SettingsStore.Save(nested, new AppSettings());
        Assert.True(File.Exists(nested));
    }

    [Fact]
    public void Defaults_StartMinimizedToTray_IsTrue()
    {
        var s = new AppSettings();
        Assert.True(s.StartMinimizedToTray);
    }

    [Fact]
    public void SaveThenLoad_RoundTrips_StartMinimizedToTray()
    {
        SettingsStore.Save(_path, new AppSettings { StartMinimizedToTray = false });
        Assert.False(SettingsStore.Load(_path).StartMinimizedToTray);
    }

    [Fact]
    public void Load_SettingsFileWithoutTheKey_KeepsTheDefault()
    {
        // A settings.json written by an older version has no startMinimizedToTray key;
        // deserialization must leave the C# default (true) in place rather than false.
        File.WriteAllText(_path, """{ "model": "qwen4-35b-a3b" }""");
        Assert.True(SettingsStore.Load(_path).StartMinimizedToTray);
    }
}