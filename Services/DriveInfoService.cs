using System.IO;
using JiaohaoOS.Models;

namespace JiaohaoOS.Services;

public static class DriveInfoService
{
    public static IReadOnlyList<DriveEntry> GetDrives()
    {
        var result = new List<DriveEntry>();
        try
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                // 仅枚举本地固定磁盘：跳过光驱/网络映射盘，避免未就绪设备在低配环境阻塞或抛错
                try
                {
                    if (d.DriveType != DriveType.Fixed) continue;
                    if (!d.IsReady) continue;
                    long total = d.TotalSize;
                    long free = d.AvailableFreeSpace;
                    string label = d.VolumeLabel;
                    string fs = d.DriveFormat;
                    result.Add(new DriveEntry
                    {
                        Name = d.Name.TrimEnd('\\'),
                        Label = label,
                        FileSystem = fs,
                        TotalBytes = total,
                        FreeBytes = free
                    });
                }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                catch (Exception) { continue; }
            }
        }
        catch (Exception) { /* 系统不允许枚举时返回空列表 */ }
        return result;
    }

    public static string FormatBytes(double bytes)
    {
        if (bytes < 0) return "0 B";
        string[] units = { "B", "KB", "MB", "GB", "TB", "PB" };
        int i = 0;
        while (bytes >= 1024 && i < units.Length - 1) { bytes /= 1024; i++; }
        return i == 0 ? $"{bytes:F0} {units[i]}" : $"{bytes:F2} {units[i]}";
    }

    public static string FormatRate(double bytesPerSec)
    {
        if (bytesPerSec <= 0) return "0 B/s";
        return FormatBytes(bytesPerSec) + "/s";
    }
}
