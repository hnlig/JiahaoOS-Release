using System.Collections.Generic;

namespace JiaohaoOS.Models;

public sealed class DriveEntry
{
    public string Name { get; init; } = "";
    public string Label { get; init; } = "";
    public string FileSystem { get; init; } = "";
    public long TotalBytes { get; init; }
    public long FreeBytes { get; init; }
    public long UsedBytes => TotalBytes > FreeBytes ? TotalBytes - FreeBytes : 0;
    public double UsedRatio => TotalBytes > 0 ? (double)UsedBytes / TotalBytes : 0;
    public string DisplayName => string.IsNullOrWhiteSpace(Label) ? Name : $"{Name}  {Label}";
}

public sealed class FileEntry
{
    public string Path { get; init; } = "";
    public string Name { get; init; } = "";
    public long Size { get; init; }
    public string Extension { get; init; } = "";
}

public sealed class TypeStat
{
    public string Extension { get; init; } = "";
    public long Bytes { get; init; }
    public int Count { get; init; }
    public double Ratio { get; init; }
}

public sealed class ScanSnapshot
{
    public string Target { get; init; } = "";
    public long Files { get; init; }
    public long Directories { get; init; }
    public long TotalBytes { get; init; }
    public double ElapsedSeconds { get; init; }
    public double BytesPerSecond { get; init; }
    public IReadOnlyList<FileEntry> TopFiles { get; init; } = System.Array.Empty<FileEntry>();
    public IReadOnlyList<TypeStat> TopTypes { get; init; } = System.Array.Empty<TypeStat>();
    public IReadOnlyList<double> RateHistory { get; init; } = System.Array.Empty<double>();
    public bool Completed { get; init; }
    public bool Cancelled { get; init; }
    public string? Error { get; init; }
}

public sealed class ProgressInfo
{
    public long Files { get; init; }
    public long Directories { get; init; }
    public long TotalBytes { get; init; }
    public double ElapsedSeconds { get; init; }
    public double BytesPerSecond { get; init; }
    public string CurrentPath { get; init; } = "";
    public IReadOnlyList<FileEntry> TopFiles { get; init; } = System.Array.Empty<FileEntry>();
    public IReadOnlyList<TypeStat> TopTypes { get; init; } = System.Array.Empty<TypeStat>();
    public IReadOnlyList<double> RateHistory { get; init; } = System.Array.Empty<double>();
}
