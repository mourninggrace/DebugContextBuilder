using System.IO;
using System.Runtime.InteropServices;
using DebugContextBuilder.Core;

namespace DebugContextBuilder.Services;

/// <summary>
/// Step 8: collects the basic system info shown in the prompt. Every value is secret-free by
/// design (AGENTS.md: never include environment variable values or tokens) — OS/runtime
/// versions, CPU count, memory, and system-disk space only. Never throws: each item degrades
/// to "unknown" individually. Safe to call from <c>Task.Run</c>.
/// </summary>
internal static class SystemInfoService
{
    public static SystemInfoSnapshot Collect()
    {
        var (total, free) = GetSystemDriveSpace();

        var snapshot = new SystemInfoSnapshot
        {
            OsDescription = SafeGet(() => RuntimeInformation.OSDescription),
            OsArchitecture = SafeGet(() => RuntimeInformation.OSArchitecture.ToString()),
            WindowsEdition = GetWindowsEdition(),
            DotsNetVersion = SafeGet(() => RuntimeInformation.FrameworkDescription),
            Is64BitProcess = Environment.Is64BitProcess, // static BCL property; never throws
            ProcessorCount = SafeGet(() => Environment.ProcessorCount),
            TotalMemoryBytes = SafeGet(() => GC.GetGCMemoryInfo().TotalAvailableMemoryBytes),
            SystemDriveTotalBytes = total,
            SystemDriveFreeBytes = free,
        };

        AppLogger.Info(
            $"System info collected: {snapshot.OsDescription ?? "?"} | {snapshot.DotsNetVersion ?? "?"} | " +
            $"{snapshot.ProcessorCount} CPU(s) | {snapshot.TotalMemoryBytes / (1024 * 1024)} MB RAM.");
        return snapshot;
    }

    /// <summary>Registry edition (e.g. "Windows 11 Pro") plus display version (e.g. "24H2").</summary>
    private static string? GetWindowsEdition()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key is null)
            {
                return null;
            }

            var productName = key.GetValue("ProductName") as string;
            var displayVersion = key.GetValue("DisplayVersion") as string;
            if (string.IsNullOrWhiteSpace(productName))
            {
                return null;
            }

            return string.IsNullOrWhiteSpace(displayVersion) ? productName : $"{productName} ({displayVersion})";
        }
        catch (Exception ex)
        {
            AppLogger.Info($"System info: registry edition lookup failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>Total/free bytes of the drive Windows runs from; (null, null) when unavailable.</summary>
    private static (long? Total, long? Free) GetSystemDriveSpace()
    {
        try
        {
            var root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            if (string.IsNullOrEmpty(root))
            {
                return (null, null);
            }

            var drive = new DriveInfo(root);
            if (!drive.IsReady)
            {
                return (null, null);
            }

            return (drive.TotalSize, drive.AvailableFreeSpace);
        }
        catch (Exception ex)
        {
            AppLogger.Info($"System info: drive space lookup failed: {ex.Message}");
            return (null, null);
        }
    }

    private static T? SafeGet<T>(Func<T> getter)
    {
        try
        {
            return getter();
        }
        catch (Exception ex)
        {
            AppLogger.Info($"System info: value unavailable ({typeof(T).Name}): {ex.Message}");
            return default;
        }
    }
}