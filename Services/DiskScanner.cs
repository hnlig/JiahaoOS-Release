using System.Diagnostics;
using System.IO;
using JiaohaoOS.Models;

namespace JiaohaoOS.Services;

/// <summary>
/// 低内存流式磁盘扫描：单次遍历同时取文件与目录，内存仅保留
/// Top-N 大文件、有限扩展名统计与速率历史，不缓存完整文件树。
/// </summary>
public sealed class DiskScanner
{
    private const int MaxTopFiles = 20;
    private const int MaxTypeKeys = 24;
    private const int MaxRateSamples = 60;
    private const int ProgressIntervalMs = 100;

    public Task<ScanSnapshot> ScanAsync(
        string rootPath,
        IProgress<ProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        // 显式放入线程池，确保调用方（UI 线程）永不阻塞
        return Task.Run(() => ScanCore(rootPath, progress, cancellationToken), cancellationToken);
    }

    private ScanSnapshot ScanCore(
        string rootPath,
        IProgress<ProgressInfo>? progress,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        long files = 0, dirs = 0, totalBytes = 0;
        long lastBytes = 0;
        double smoothBps = 0;
        var lastReport = Stopwatch.StartNew();
        var rateHistory = new List<double>(MaxRateSamples);
        var topFiles = new List<FileEntry>(MaxTopFiles + 1);
        var typeMap = new Dictionary<string, (long Bytes, int Count)>(StringComparer.OrdinalIgnoreCase);
        string currentPath = rootPath;
        string? error = null;

        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = true,
            ReturnSpecialDirectories = false,
            AttributesToSkip = FileAttributes.ReparsePoint, // 防止符号链接环路
            MatchType = MatchType.Simple
        };

        try
        {
            var root = new DirectoryInfo(rootPath);
            long loopCount = 0;
            foreach (var item in root.EnumerateFileSystemInfos("*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                // 大规模遍历时定期回收 Gen0，抑制工作集持续膨胀
                if (++loopCount % 50000 == 0) GC.Collect(0, GCCollectionMode.Optimized);

                if (item is DirectoryInfo)
                {
                    dirs++;
                    continue;
                }

                long size;
                try { size = ((FileInfo)item).Length; }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }

                files++;
                totalBytes += size;
                currentPath = item.FullName;

                var ext = string.IsNullOrEmpty(item.Extension) ? "[无扩展名]" : item.Extension.ToLowerInvariant();
                if (typeMap.TryGetValue(ext, out var stat))
                    typeMap[ext] = (stat.Bytes + size, stat.Count + 1);
                else if (typeMap.Count < MaxTypeKeys || ext == "[无扩展名]")
                    typeMap[ext] = (size, 1);
                else
                    typeMap["[其他]"] = (typeMap.TryGetValue("[其他]", out var other) ? other.Bytes + size : size,
                                         typeMap.TryGetValue("[其他]", out var other2) ? other2.Count + 1 : 1);

                if (size > 0 && (topFiles.Count < MaxTopFiles || size > topFiles[^1].Size))
                {
                    var entry = new FileEntry
                    {
                        Path = item.FullName,
                        Name = item.Name,
                        Size = size,
                        Extension = ext
                    };
                    int idx = topFiles.BinarySearch(entry, Comparer<FileEntry>.Create((a, b) => b.Size.CompareTo(a.Size)));
                    if (idx < 0) idx = ~idx;
                    topFiles.Insert(Math.Min(idx, topFiles.Count), entry);
                    if (topFiles.Count > MaxTopFiles) topFiles.RemoveAt(MaxTopFiles);
                }

                if (lastReport.ElapsedMilliseconds >= ProgressIntervalMs)
                {
                    double sec = Math.Max(0.001, sw.Elapsed.TotalSeconds);
                    double dtSec = Math.Max(0.001, lastReport.Elapsed.TotalSeconds / 1000.0);
                    double instant = Math.Max(0, (totalBytes - lastBytes) / dtSec);
                    smoothBps = smoothBps <= 0 ? instant : smoothBps * 0.78 + instant * 0.22;
                    double bps = smoothBps;
                    lastBytes = totalBytes;
                    rateHistory.Add(bps);
                    if (rateHistory.Count > MaxRateSamples) rateHistory.RemoveAt(0);
                    lastReport.Restart();

                    progress?.Report(new ProgressInfo
                    {
                        Files = files,
                        Directories = dirs,
                        TotalBytes = totalBytes,
                        ElapsedSeconds = sec,
                        BytesPerSecond = bps,
                        CurrentPath = currentPath,
                        TopFiles = topFiles.ToArray(),
                        TopTypes = BuildTypes(typeMap, totalBytes),
                        RateHistory = rateHistory.ToArray()
                    });
                }
            }
        }
        catch (OperationCanceledException)
        {
            sw.Stop();
            return new ScanSnapshot
            {
                Target = rootPath, Files = files, Directories = dirs, TotalBytes = totalBytes,
                ElapsedSeconds = sw.Elapsed.TotalSeconds,
                BytesPerSecond = sw.Elapsed.TotalSeconds > 0 ? totalBytes / sw.Elapsed.TotalSeconds : 0,
                TopFiles = topFiles.ToArray(), TopTypes = BuildTypes(typeMap, totalBytes),
                RateHistory = rateHistory.ToArray(), Cancelled = true
            };
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }

        sw.Stop();
        return new ScanSnapshot
        {
            Target = rootPath,
            Files = files,
            Directories = dirs,
            TotalBytes = totalBytes,
            ElapsedSeconds = sw.Elapsed.TotalSeconds,
            BytesPerSecond = sw.Elapsed.TotalSeconds > 0 ? totalBytes / sw.Elapsed.TotalSeconds : 0,
            TopFiles = topFiles.ToArray(),
            TopTypes = BuildTypes(typeMap, totalBytes),
            RateHistory = rateHistory.ToArray(),
            Completed = error is null,
            Error = error
        };
    }

    private static IReadOnlyList<TypeStat> BuildTypes(Dictionary<string, (long Bytes, int Count)> map, long total)
    {
        var list = new List<TypeStat>(map.Count);
        foreach (var kv in map)
            list.Add(new TypeStat { Extension = kv.Key, Bytes = kv.Value.Bytes, Count = kv.Value.Count,
                                    Ratio = total > 0 ? (double)kv.Value.Bytes / total : 0 });
        list.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));
        return list;
    }
}
