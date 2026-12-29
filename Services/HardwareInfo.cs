using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace JiaohaoOS.Services;

/// <summary>本地硬件信息读取，全部快速 API / 注册表，无网络请求。</summary>
public static class HardwareInfo
{
    public sealed class Info
    {
        public string CpuName { get; init; } = "";
        public int CpuBaseMhz { get; init; }
        public int CpuCores { get; init; }
        public int CpuThreads { get; init; }
        public double MemoryGB { get; init; }
        public string OsName { get; init; } = "";
        public string OsVersion { get; init; } = "";
        public string Architecture { get; init; } = "";
        public string MachineName { get; init; } = "";
        public string UserName { get; init; } = "";
        public string GpuName { get; init; } = "";
        public int DriveCount { get; init; }
        public string NetworkAdapters { get; init; } = "";
        public string Uptime { get; init; } = "";
    }

    public static Info Collect()
    {
        string cpu = "未知处理器";
        int baseMhz = 0;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            cpu = key?.GetValue("ProcessorNameString")?.ToString()?.Trim() ?? Environment.ProcessorCount + " 核处理器";
            if (int.TryParse(key?.GetValue("~MHz")?.ToString(), out int mhz)) baseMhz = mhz;
        }
        catch { cpu = Environment.ProcessorCount + " 核处理器"; }

        string gpu = "未检测到";
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\0000");
            gpu = key?.GetValue("DriverDesc")?.ToString()?.Trim() ?? "未检测到";
        }
        catch { }

        double memGB = 0;
        try
        {
            var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            GlobalMemoryStatusEx(ref m);
            memGB = m.ullTotalPhys / 1073741824.0;
        }
        catch { }

        var adapters = new List<string>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                if (ni.OperationalStatus == OperationalStatus.Up && ni.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    adapters.Add(ni.Name);
        }
        catch { }

        int drives = 0;
        try { foreach (var d in DriveInfo.GetDrives()) if (d.IsReady) drives++; } catch { }

        var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
        return new Info
        {
            CpuName = cpu,
            CpuBaseMhz = baseMhz,
            CpuCores = Environment.ProcessorCount,
            CpuThreads = Environment.ProcessorCount,
            MemoryGB = memGB,
            OsName = RuntimeInformation.OSDescription.Trim(),
            OsVersion = Environment.OSVersion.Version.ToString(),
            Architecture = RuntimeInformation.OSArchitecture.ToString(),
            MachineName = Environment.MachineName,
            UserName = Environment.UserName,
            GpuName = gpu,
            DriveCount = drives,
            NetworkAdapters = adapters.Count > 0 ? string.Join(" / ", adapters.Take(3)) : "无活动网卡",
            Uptime = $"{up.Days} 天 {up.Hours} 小时 {up.Minutes} 分"
        };
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }
}
