using System.Text;

namespace DebugContextBuilder.Core;

/// <summary>
/// Pure formatting of the "## System information" prompt section (step 8): renders a
/// <see cref="SystemInfoSnapshot"/> as short bullets, skips unknown values, applies a character
/// budget with a visible note (AGENTS.md: "show the user what was truncated"). No I/O — the app's
/// <c>SystemInfoService</c> collects the snapshot.
/// </summary>
public static class SystemInfoFormatter
{
    private const string Header = "## System information\n";
    private const string Unknown = "(unknown)";

    /// <summary>
    /// Builds the section. A snapshot with every field missing still produces a section that says
    /// what is unknown — the model should know the app looked.
    /// </summary>
    public static SystemInfoSection FormatSection(SystemInfoSnapshot snapshot, int maxChars)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (maxChars < 1)
        {
            maxChars = 1;
        }

        var sb = new StringBuilder(Header);
        var omitted = 0;

        foreach (var line in BuildLines(snapshot))
        {
            // Budget check includes the "- " prefix and newline (2 chars overhead per bullet).
            if (sb.Length + line.Length + 2 > maxChars)
            {
                omitted++;
                continue;
            }

            sb.Append("- ").Append(line).Append('\n');
        }

        // Remove the trailing newline of the last bullet; the omission note replaces it when present.
        if (sb.Length > Header.Length && sb[^1] == '\n')
        {
            sb.Length--;
        }

        if (omitted > 0)
        {
            if (sb.Length > Header.Length)
            {
                sb.Append('\n');
            }

            sb.Append($"[… {omitted} system info line(s) omitted …]");
        }

        return new SystemInfoSection
        {
            Section = sb.ToString(),
            WasTruncated = omitted > 0,
        };
    }

    private static IEnumerable<string> BuildLines(SystemInfoSnapshot s)
    {
        var os = s.OsDescription ?? Unknown;
        if (!string.IsNullOrEmpty(s.WindowsEdition))
        {
            os = $"{s.WindowsEdition}, {os}";
        }

        if (!string.IsNullOrEmpty(s.OsArchitecture))
        {
            os += $" ({s.OsArchitecture})";
        }

        yield return $"OS: {os}";

        var runtime = s.DotsNetVersion ?? Unknown;
        runtime += s.Is64BitProcess is { } bit64
            ? bit64
                ? " (64-bit process)"
                : " (32-bit process)"
            : "";
        yield return $"Runtime: {runtime}";

        yield return s.ProcessorCount > 0
            ? $"CPU: {s.ProcessorCount} logical processor(s)"
            : $"CPU: {Unknown}";

        yield return s.TotalMemoryBytes > 0
            ? $"Memory: {FormatBytes(s.TotalMemoryBytes)} total"
            : $"Memory: {Unknown}";

        if (s.SystemDriveTotalBytes is { } total && total > 0)
        {
            var free = s.SystemDriveFreeBytes is { } f
                ? $"{FormatBytes(f)} free of {FormatBytes(total)}"
                : $"{Unknown} free of {FormatBytes(total)}";
            yield return $"System disk: {free}";
        }
    }

    /// <summary>Human-readable size: KB/MB/GB with one decimal (GiB units, labelled GB for brevity).</summary>
    public static string FormatBytes(long bytes)
    {
        const double Kb = 1024d;
        var mb = Kb * Kb;
        var gb = mb * Kb;

        if (bytes >= gb)
        {
            return $"{bytes / gb:0.0} GB";
        }

        if (bytes >= mb)
        {
            return $"{bytes / mb:0.0} MB";
        }

        return $"{bytes / Kb:0.0} KB";
    }
}