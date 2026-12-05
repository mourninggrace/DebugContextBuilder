using DebugContextBuilder.Core;
using Xunit;

namespace DebugContextBuilder.Tests;

public class AppPathsTests
{
    [Fact]
    public void AppDataRoot_EndsWithAppFolderName()
    {
        var root = AppPaths.GetAppDataRoot();
        Assert.EndsWith(AppPaths.AppFolderName, root);
    }

    [Fact]
    public void AppDataRoot_IsUnderLocalApplicationData()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var root = AppPaths.GetAppDataRoot();
        Assert.StartsWith(localAppData, root);
    }

    [Fact]
    public void LogFile_IsInsideLogsFolder()
    {
        var logDir = AppPaths.GetLogDirectory();
        Assert.EndsWith("logs", logDir);
        Assert.Equal(Path.Combine(logDir, "app.log"), AppPaths.GetLogFile());
    }

    [Fact]
    public void SettingsAndHistory_AreInsideAppDataRoot()
    {
        var root = AppPaths.GetAppDataRoot();
        Assert.StartsWith(root, AppPaths.GetSettingsFile());
        Assert.StartsWith(root, AppPaths.GetHistoryFile());
        Assert.EndsWith("settings.json", AppPaths.GetSettingsFile());
        Assert.EndsWith("history.db", AppPaths.GetHistoryFile());
    }
}