using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace JiaohaoOS.Services;

/// <summary>轻量系统指标采样：Win32 API 差分 + 电池/频率，无 PerformanceCounter 常驻开销。</summary>
public sealed class SystemMetrics
{
    private long _prevIdle, _prevKernel, _prevUser;
    private long _prevRecv, _prevSent;
    private bool _initialized;
    private NetworkInterface[]? _nics;      // 网卡列表缓存（30s 刷新一次，避免每秒枚举全部网卡）
    private long _nicsTick;
    private Process? _self;
    private static IntPtr _cpuBuf;
    private static int _cpuBufCount;

    public sealed class Sample
    {
        public double Cpu { get; init; }
        public double MemoryUsedPercent { get; init; }
        public double MemoryUsedGB { get; init; }
        public double MemoryTotalGB { get; init; }
        public double NetRecvKBps { get; init; }
        public double NetSentKBps { get; init; }
        public int ProcessCount { get; init; }
        public double AppMemoryMB { get; init; }
        public double CpuCurrentMhz { get; init; }
        public double CpuMaxMhz { get; init; }
        public bool HasBattery { get; init; }
        public int BatteryPercent { get; init; }
        public bool BatteryCharging { get; init; }
    }

    public Sample Collect()
    {
        GetSystemTimes(out long idle, out long kernel, out long user);
        double cpu = 0;
        if (_initialized)
        {
            long total = (kernel - _prevKernel) + (user - _prevUser);
            long busy = total - (idle - _prevIdle);
            if (total > 0) cpu = Math.Max(0, Math.Min(100, busy * 100.0 / total));
        }
        _prevIdle = idle; _prevKernel = kernel; _prevUser = user;

        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        GlobalMemoryStatusEx(ref mem);
        double totalGB = mem.ullTotalPhys / 1073741824.0;
        double usedGB = (mem.ullTotalPhys - mem.ullAvailPhys) / 1073741824.0;
        double usedPct = mem.dwMemoryLoad;

        long recv = 0, sent = 0;
        try
        {
            long nowTick = Environment.TickCount64;
            if (_nics is null || nowTick - _nicsTick > 30000)
            {
                var list = new List<NetworkInterface>(6);
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    list.Add(ni);
                }
                _nics = list.ToArray();
                _nicsTick = nowTick;
            }
            foreach (var ni in _nics)
            {
                try
                {
                    var st = ni.GetIPv4Statistics();
                    recv += st.BytesReceived;
                    sent += st.BytesSent;
                }
                catch { /* 单个网卡异常忽略 */ }
            }
        }
        catch { /* 忽略无权限网卡 */ }

        double recvKB = 0, sentKB = 0;
        if (_initialized)
        {
            recvKB = Math.Max(0, recv - _prevRecv) / 1024.0;
            sentKB = Math.Max(0, sent - _prevSent) / 1024.0;
        }
        _prevRecv = recv; _prevSent = sent;
        _initialized = true;

        var (mhzNow, mhzMax) = ReadCpuFrequency();
        var (hasBat, batPct, charging) = ReadBattery();

        double appMB = 0;
        try
        {
            _self ??= Process.GetCurrentProcess();
            _self.Refresh();
            appMB = _self.WorkingSet64 / 1048576.0;
        }
        catch { /* ignore */ }
        return new Sample
        {
            Cpu = cpu,
            MemoryUsedPercent = usedPct,
            MemoryUsedGB = usedGB,
            MemoryTotalGB = totalGB,
            NetRecvKBps = recvKB,
            NetSentKBps = sentKB,
            ProcessCount = ReadProcessCount(),
            AppMemoryMB = appMB,
            CpuCurrentMhz = mhzNow,
            CpuMaxMhz = mhzMax,
            HasBattery = hasBat,
            BatteryPercent = batPct,
            BatteryCharging = charging
        };
    }

    // ---------- 进程数（GetPerformanceInfo，零分配，避免每秒枚举全部进程） ----------
    private static int ReadProcessCount()
    {
        try
        {
            var info = new PERFORMANCE_INFORMATION { cb = (uint)Marshal.SizeOf<PERFORMANCE_INFORMATION>() };
            if (GetPerformanceInfo(out info, info.cb)) return (int)info.ProcessCount;
        }
        catch { /* ignore */ }
        try { return Process.GetProcesses().Length; } catch { return 0; }
    }

    // ---------- CPU 实时频率（CallNtPowerInformation，复用非托管缓冲区） ----------
    private static (double Current, double Max) ReadCpuFrequency()
    {
        try
        {
            int count = Environment.ProcessorCount;
            int size = Marshal.SizeOf<PROCESSOR_POWER_INFORMATION>();
            if (_cpuBuf == IntPtr.Zero || _cpuBufCount != count)
            {
                if (_cpuBuf != IntPtr.Zero) Marshal.FreeHGlobal(_cpuBuf);
                _cpuBuf = Marshal.AllocHGlobal(size * count);
                _cpuBufCount = count;
            }
            uint status = CallNtPowerInformation(11, IntPtr.Zero, 0, _cpuBuf, (uint)(size * count));
            if (status != 0) return (0, 0);
            double cur = 0, max = 0;
            for (int i = 0; i < count; i++)
            {
                var info = Marshal.PtrToStructure<PROCESSOR_POWER_INFORMATION>(_cpuBuf + i * size);
                cur += info.CurrentMhz;
                max = Math.Max(max, info.MaxMhz);
            }
            return (cur / count, max);
        }
        catch { return (0, 0); }
    }

    // ---------- 电池状态 ----------
    private static (bool Has, int Percent, bool Charging) ReadBattery()
    {
        try
        {
            if (!GetSystemPowerStatus(out var sps)) return (false, 0, false);
            if (sps.BatteryFlag == 128 || sps.BatteryLifePercent == 255) return (false, 0, false);
            bool charging = (sps.BatteryFlag & 8) != 0 || sps.ACLineStatus == 1;
            return (true, sps.BatteryLifePercent, charging);
        }
        catch { return (false, 0, false); }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out long lpIdleTime, out long lpKernelTime, out long lpUserTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool GetPerformanceInfo(out PERFORMANCE_INFORMATION pPerformanceInformation, uint cb);

    [StructLayout(LayoutKind.Sequential)]
    private struct PERFORMANCE_INFORMATION
    {
        public uint cb;
        public UIntPtr CommitTotal;
        public UIntPtr CommitLimit;
        public UIntPtr CommitPeak;
        public UIntPtr PhysicalTotal;
        public UIntPtr PhysicalAvailable;
        public UIntPtr SystemCache;
        public UIntPtr KernelTotal;
        public UIntPtr KernelPaged;
        public UIntPtr KernelNonpaged;
        public UIntPtr PageSize;
        public uint HandleCount;
        public uint ProcessCount;
        public uint ThreadCount;
    }

    [DllImport("powrprof.dll")]
    private static extern uint CallNtPowerInformation(int InformationLevel, IntPtr lpInputBuffer,
        uint nInputBufferSize, IntPtr lpOutputBuffer, uint nOutputBufferSize);

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESSOR_POWER_INFORMATION
    {
        public uint Number;
        public uint MaxMhz;
        public uint CurrentMhz;
        public uint MhzLimit;
        public uint MaxIdleState;
        public uint CurrentIdleState;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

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
