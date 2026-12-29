using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace JiaohaoOS.Services;

/// <summary>
/// 独立显卡实时状态（利用率 / 显存 / 温度 / 功耗）。
/// 仅当系统存在 nvidia-smi 时后台异步轮询并缓存，绝不在 UI 线程阻塞。
/// </summary>
public static class GpuMonitor
{
    public sealed class Sample
    {
        public bool Available { get; init; }
        public double Util { get; init; }
        public double MemUsedMB { get; init; }
        public double MemTotalMB { get; init; }
        public double TempC { get; init; }
        public double PowerW { get; init; }
    }

    private static Sample _cached = new() { Available = false };
    private static string? _smiPath;
    private static bool _probed;
    private static int _busy;
    private static DateTime _lastRun = DateTime.MinValue;

    public static Sample Current => _cached;

    /// <summary>非阻塞触发一次刷新（节流 1.5s）；UI 直接读取 Current 缓存。</summary>
    public static void RefreshAsync()
    {
        if ((DateTime.Now - _lastRun).TotalMilliseconds < 1500) return;
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return;
        _lastRun = DateTime.Now;

        _ = Task.Run(() =>
        {
            try
            {
                if (!_probed)
                {
                    _probed = true;
                    string[] candidates =
                    {
                        Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                            "NVIDIA Corporation", "NVSMI", "nvidia-smi.exe")
                    };
                    _smiPath = candidates.FirstOrDefault(File.Exists);
                }
                if (_smiPath is null) { _cached = new Sample { Available = false }; return; }

                var psi = new ProcessStartInfo
                {
                    FileName = _smiPath,
                    Arguments = "--query-gpu=utilization.gpu,memory.used,memory.total,temperature.gpu,power.draw --format=csv,noheader,nounits",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using var p = Process.Start(psi);
                if (p is null) return;
                string output = p.StandardOutput.ReadLine() ?? "";
                if (!p.WaitForExit(700))
                {
                    try { p.Kill(entireProcessTree: true); } catch { }
                    return;
                }
                var parts = output.Split(',');
                if (parts.Length < 5) return;

                static double Parse(string s) =>
                    double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

                _cached = new Sample
                {
                    Available = true,
                    Util = Parse(parts[0]),
                    MemUsedMB = Parse(parts[1]),
                    MemTotalMB = Parse(parts[2]),
                    TempC = Parse(parts[3]),
                    PowerW = Parse(parts[4])
                };
            }
            catch { _cached = new Sample { Available = false }; }
            finally { Interlocked.Exchange(ref _busy, 0); }
        });
    }
}
