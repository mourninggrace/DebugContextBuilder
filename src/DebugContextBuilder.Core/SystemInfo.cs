namespace DebugContextBuilder.Core;

/// <summary>
/// Basic machine/runtime facts collected for the prompt (step 8). Deliberately shallow and
/// secret-free: no environment variable values, no usernames, no tokens (AGENTS.md hard rule).
/// Every field is optional — the formatter renders "(unknown)" for anything missing.
/// </summary>
public sealed class SystemInfoSnapshot
{
    /// <summary>e.g. "Microsoft Windows 11.0.26100" (may carry a registry edition like "Windows 11 Pro").</summary>
    public string? OsDescription { get; init; }

    /// <summary>OS architecture, e.g. "X64", "ARM64".</summary>
    public string? OsArchitecture { get; init; }

    /// <summary>Windows edition/display version from the registry, e.g. "Windows 11 Pro (24H2)". Null when unavailable.</summary>
    public string? WindowsEdition { get; init; }

    /// <summary>.NET runtime description, e.g. ".NET 10.0.11".</summary>
    public string? DotsNetVersion { get; init; }

    /// <summary>True when this process runs 64-bit; null = unknown.</summary>
    public bool? Is64BitProcess { get; init; }

    /// <summary>Logical processor count (0 = unknown).</summary>
    public int ProcessorCount { get; init; }

    /// <summary>Total physical memory in bytes (0 = unknown).</summary>
    public long TotalMemoryBytes { get; init; }

    /// <summary>System drive (usually C:) total size in bytes (null = unknown/unready).</summary>
    public long? SystemDriveTotalBytes { get; init; }

    /// <summary>System drive free space in bytes (null = unknown/unready).</summary>
    public long? SystemDriveFreeBytes { get; init; }
}

/// <summary>Output of <see cref="SystemInfoFormatter.FormatSection"/>: the markdown block for the prompt.</summary>
public sealed class SystemInfoSection
{
    /// <summary>The markdown block to insert into the prompt (always non-empty).</summary>
    public required string Section { get; init; }

    /// <summary>True when the character budget cut bullets (a visible note is appended).</summary>
    public bool WasTruncated { get; init; }
}