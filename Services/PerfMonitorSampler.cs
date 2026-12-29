using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace JiaohaoOS.Services;

/// <summary>
/// 磁盘扫描页内嵌的轻量实时性能采样：
/// CPU / 内存（Win32 API 差分）、磁盘读写速率（PDH 英文计数器，PhysicalDisk(_Total)，失败回退 LogicalDisk 再降级为 N/A）、
/// 网络收发（网卡字节差分）。全部按需采样，无常驻线程、无第三方库、无管理员权限要求。
/// </summary>
public sealed class PerfMonitorSampler : IDisposable
{
    public sealed class Snapshot
    {
        public double CpuPercent { get; init; }
        public double MemPercent { get; init; }
        public double MemUsedGB { get; init; }
        public double MemTotalGB { get; init; }
        public double DiskReadMBps { get; init; }
        public double DiskWriteMBps { get; init; }
        public bool DiskAvailable { get; init; }
        public double NetRecvKBps { get; init; }
        public double NetSentKBps { get; init; }
        public bool NetAvailable { get; init; }
    }

    private long _prevIdle, _prevKernel, _prevUser;
    private long _prevRecv, _prevSent;
    private long _prevTicks;
    private bool _hasCpuBase, _hasNetBase;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private Snapshot? _last;

    private IntPtr _pdhQuery, _pdhRead, _pdhWrite;
    private bool _disposed;

    public PerfMonitorSampler()
    {
        PrimeCpu();
        PrimeNet();
        TryInitPdh();
    }

    /// <summary>执行一次采样（建议在后台线程调用，约每秒一次）。</summary>
    public Snapshot Sample()
    {
        // 采样间隔过短时（<200 ms）复用上次结果，避免 PDH/差分抖动
        if (_last is not null && _clock.ElapsedMilliseconds - _prevTicks < 200) return _last;
        _prevTicks = _clock.ElapsedMilliseconds;

        double cpu = 0;
        if (GetSystemTimes(out long idle, out long kernel, out long user))
        {
            if (_hasCpuBase)
            {
                long total = (kernel - _prevKernel) + (user - _prevUser);
                long busy = total - (idle - _prevIdle);
                if (total > 0) cpu = Math.Max(0, Math.Min(100, busy * 100.0 / total));
            }
            _prevIdle = idle; _prevKernel = kernel; _prevUser = user;
            _hasCpuBase = true;
        }

        double memPct = 0, usedGB = 0, totalGB = 0;
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (GlobalMemoryStatusEx(ref mem))
        {
            totalGB = mem.ullTotalPhys / 1073741824.0;
            usedGB = (mem.ullTotalPhys - mem.ullAvailPhys) / 1073741824.0;
            memPct = totalGB > 0 ? usedGB / totalGB * 100.0 : mem.dwMemoryLoad;
        }

        double recvKB = 0, sentKB = 0;
        bool netOk = TryReadNet(out long recv, out long sent);
        if (netOk)
        {
            if (_hasNetBase)
            {
                double dt = Math.Max(0.2, (Environment.TickCount64 - _prevNetTick) / 1000.0);
                recvKB = Math.Max(0, recv - _prevRecv) / 1024.0 / dt;
                sentKB = Math.Max(0, sent - _prevSent) / 1024.0 / dt;
            }
            _prevRecv = recv; _prevSent = sent;
            _prevNetTick = Environment.TickCount64;
            _hasNetBase = true;
        }

        bool diskOk = false;
        double readMB = 0, writeMB = 0;
        if (_pdhQuery != IntPtr.Zero && PdhCollectQueryData(_pdhQuery) == 0)
        {
            if (TryCounter(_pdhRead, out double r) && TryCounter(_pdhWrite, out double w))
            {
                readMB = Math.Max(0, r) / 1048576.0;
                writeMB = Math.Max(0, w) / 1048576.0;
                diskOk = true;
            }
        }

        var snap = new Snapshot
        {
            CpuPercent = cpu,
            MemPercent = memPct,
            MemUsedGB = usedGB,
            MemTotalGB = totalGB,
            DiskReadMBps = readMB,
            DiskWriteMBps = writeMB,
            DiskAvailable = diskOk,
            NetRecvKBps = recvKB,
            NetSentKBps = sentKB,
            NetAvailable = netOk
        };
        _last = snap;
        return snap;
    }

    private long _prevNetTick;
    private NetworkInterface[]? _nics;
    private long _nicsTick;

    private void PrimeCpu()
    {
        if (GetSystemTimes(out long idle, out long kernel, out long user))
        {
            _prevIdle = idle; _prevKernel = kernel; _prevUser = user;
            _hasCpuBase = true;
        }
    }

    private void PrimeNet()
    {
        if (TryReadNet(out long recv, out long sent))
        {
            _prevRecv = recv; _prevSent = sent;
            _prevNetTick = Environment.TickCount64;
            _hasNetBase = true;
        }
    }

    private bool TryReadNet(out long recv, out long sent)
    {
        recv = 0; sent = 0;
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
            bool any = false;
            foreach (var ni in _nics)
            {
                try
                {
                    var st = ni.GetIPv4Statistics();
                    recv += st.BytesReceived;
                    sent += st.BytesSent;
                    any = true;
                }
                catch { /* 单个网卡异常忽略 */ }
            }
            return any;
        }
        catch { return false; }
    }

    private void TryInitPdh()
    {
        try
        {
            if (OpenWith("PhysicalDisk")) return;
            if (OpenWith("LogicalDisk")) return;
        }
        catch { /* ignore */ }
        ClosePdh();
    }

    private bool OpenWith(string category)
    {
        if (PdhOpenQueryW(null, IntPtr.Zero, out IntPtr query) != 0) return false;
        IntPtr read = IntPtr.Zero, write = IntPtr.Zero;
        uint r1 = PdhAddEnglishCounterW(query, $@"\{category}(_Total)\Disk Read Bytes/sec", IntPtr.Zero, out read);
        uint r2 = PdhAddEnglishCounterW(query, $@"\{category}(_Total)\Disk Write Bytes/sec", IntPtr.Zero, out write);
        if (r1 != 0 || r2 != 0)
        {
            PdhCloseQuery(query);
            return false;
        }
        // 首次采集建立基线
        PdhCollectQueryData(query);
        _pdhQuery = query;
        _pdhRead = read;
        _pdhWrite = write;
        return true;
    }

    private static bool TryCounter(IntPtr counter, out double value)
    {
        value = 0;
        uint status = PdhGetFormattedCounterValue(counter, PDH_FMT_DOUBLE, out _, out PDH_FMT_COUNTERVALUE v);
        if (status != 0) return false;
        value = v.DoubleValue;
        return true;
    }

    private void ClosePdh()
    {
        if (_pdhQuery != IntPtr.Zero)
        {
            try { PdhCloseQuery(_pdhQuery); } catch { /* ignore */ }
            _pdhQuery = IntPtr.Zero;
            _pdhRead = IntPtr.Zero;
            _pdhWrite = IntPtr.Zero;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ClosePdh();
    }

    // ---------- Win32 / PDH ----------
    private const uint PDH_FMT_DOUBLE = 0x00000200;

    [StructLayout(LayoutKind.Explicit)]
    private struct PDH_FMT_COUNTERVALUE
    {
        [FieldOffset(0)] public uint CStatus;
        [FieldOffset(8)] public double DoubleValue;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out long lpIdleTime, out long lpKernelTime, out long lpUserTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQueryW(string? szDataSource, IntPtr dwUserData, out IntPtr phQuery);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounterW(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr hQuery);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr hCounter, uint dwFormat, out uint lpdwType, out PDH_FMT_COUNTERVALUE pValue);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr hQuery);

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
