using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace JiaohaoOS.Services;

/// <summary>
/// 弹出真实 CMD 窗口执行 dir /s 目录遍历，向用户展示底层扫描过程。
/// 主程序统计由 DiskScanner 独立并行完成，二者互不阻塞。
/// </summary>
public sealed class CmdScanner : IDisposable
{
    private Process? _process;
    private readonly object _gate = new();
    private CancellationTokenSource? _closeCts;
    private CancellationTokenSource? _gateCts;

    public bool IsRunning => _process is not null && !_process.HasExited;

    /// <summary>弹出 CMD 并定位到屏幕右侧，避免遮挡主界面核心数据。</summary>
    public void Start(string driveLetter, bool keepOpenAfterScan)
    {
        StopImmediate();

        var drive = driveLetter.TrimEnd('\\', '/').ToUpperInvariant();
        if (drive.Length == 1) drive += ":";
        var stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

        // 纯 CMD 命令：设置标题/配色 → 打印横幅 → 执行真实 dir /s 遍历 → 打印结束标记
        var script = new StringBuilder();
        script.Append($"title JIAOHAO OS DISK SCAN :: {drive}  [LIVE TRAVERSAL]");
        script.Append(" & color 0B");
        // 恢复系统默认控制台窗口尺寸（120 列 × 30 行）；Windows Terminal 托管时忽略即可
        script.Append(" & mode con cols=120 lines=30 >nul 2>nul");
        script.Append(" & chcp 65001 >nul");
        script.Append(" & echo.");
        script.Append(" & echo  ================================================================");
        script.Append(" & echo   JIAOHAO OS  /  CMD DIRECTORY TRAVERSAL");
        script.Append(" & echo  ================================================================");
        script.Append($" & echo   TARGET : {drive}\\");
        script.Append($" & echo   START  : {stamp}");
        script.Append(" & echo   COMMAND: dir /s /a-d /-c");
        script.Append(" & echo   NOTE   : 正在逐目录枚举磁盘条目，主界面同步进行高效统计...");
        script.Append(" & echo  ================================================================");
        script.Append(" & echo.");
        script.Append($" & dir {drive}\\ /s /a-d /-c /-n");
        script.Append(" & echo.");
        script.Append(" & echo  ================================================================");
        script.Append(" & echo   [DIR TRAVERSAL FINISHED]");
        if (keepOpenAfterScan)
            script.Append(" & echo   [KEEP-OPEN MODE] 请手动关闭此 CMD 窗口或输入 exit");
        else
            script.Append(" & echo   [AUTO-CLOSE] 主程序统计完成后将自动关闭此窗口");
        script.Append(" & echo  ================================================================");
        script.Append(" & echo.");
        if (keepOpenAfterScan) script.Append(" & cmd /k");

        var psi = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/c " + script,
            UseShellExecute = false,  // 创建经典 conhost 控制台窗口，便于定位与自动关闭
            CreateNoWindow = false,
            WindowStyle = ProcessWindowStyle.Normal
        };

        try
        {
            var proc = Process.Start(psi);
            if (proc is null) return;
            lock (_gate) _process = proc;

            try { proc.PriorityClass = ProcessPriorityClass.BelowNormal; }
            catch { /* 进程可能已退出 */ }

            // 稍后把 CMD / 终端窗口置顶并定位到右侧，确保浮动窗口始终盖在主界面之上
            _ = Task.Run(async () =>
            {
                await Task.Delay(220);
                try
                {
                    IntPtr hwnd = IntPtr.Zero;
                    // Win11 下 cmd.exe 由 Windows Terminal 托管，需按标题查找宿主窗口
                    for (int attempt = 0; attempt < 14 && hwnd == IntPtr.Zero; attempt++)
                    {
                        if (!proc.HasExited)
                        {
                            proc.Refresh();
                            hwnd = proc.MainWindowHandle;
                        }
                        if (hwnd == IntPtr.Zero) hwnd = FindWindowByTitleContains("JIAOHAO OS DISK SCAN");
                        if (hwnd == IntPtr.Zero) await Task.Delay(180);
                    }
                    if (hwnd == IntPtr.Zero) return;

                    // 恢复系统默认控制台窗口大小（默认 120 列 × 30 行 ≈ 1096×612 DIP，按窗口 DPI 换算像素）
                    // 不再强制缩小为 820×560；经典 conhost 同步由脚本 mode con 设为 120×30，Windows Terminal 则按此默认规格调整
                    ShowWindow(hwnd, SW_SHOWNORMAL);
                    await Task.Delay(220);

                    double scale = 1.0;
                    try
                    {
                        uint dpi = GetDpiForWindow(hwnd);
                        if (dpi >= 96 && dpi <= 480) scale = dpi / 96.0;
                    }
                    catch { /* 旧系统回退 96 DPI */ }

                    // 物理工作区（取窗口所在显示器）
                    double workL = 0, workT = 0, workR = 0, workB = 0;
                    IntPtr mon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                    var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                    if (mon != IntPtr.Zero && GetMonitorInfo(mon, ref mi))
                    {
                        workL = mi.rcWork.Left; workT = mi.rcWork.Top;
                        workR = mi.rcWork.Right; workB = mi.rcWork.Bottom;
                    }
                    else
                    {
                        var area = System.Windows.SystemParameters.WorkArea;
                        workL = area.Left * scale; workT = area.Top * scale;
                        workR = area.Right * scale; workB = area.Bottom * scale;
                    }
                    double workW = Math.Max(320, workR - workL);
                    double workH = Math.Max(240, workB - workT);

                    // 默认控制台尺寸：120 列 × 30 行（以常见终端字符单元格 9×18 DIP + 窗口边框/标题栏估算）
                    double targetW = 1096 * scale;
                    double targetH = 612 * scale;
                    double fit = Math.Min(1.0, Math.Min(workW * 0.94 / targetW, workH * 0.90 / targetH));
                    int w = Math.Max(420, (int)(targetW * fit));
                    int h = Math.Max(280, (int)(targetH * fit));
                    int x = (int)(workR - w - 24 * scale);
                    if (x < workL + 8) x = (int)(workL + 8);
                    int y = (int)(workT + 56 * scale);
                    if (y + h > workB - 8) y = (int)Math.Max(workT, workB - h - 8);
                    SetWindowPos(hwnd, HWND_TOPMOST, x, y, w, h, SWP_SHOWWINDOW);
                }
                catch { /* 忽略窗口定位失败 */ }
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine("CMD launch failed: " + ex.Message);
        }
    }


    /// <summary>
    /// 回车确认门：先弹出 CMD 窗口等待用户按回车（不校验输入内容，任意输入或直接回车均继续），
    /// 回车后该窗口继续执行 dir 遍历（runTraversal=true）或关闭，并通过 onEnter 回调通知主界面开始扫描。
    /// 用户直接关闭窗口时回调 onAborted。返回值表示 CMD 进程是否成功启动。
    /// </summary>
    public bool StartEnterGate(string driveLetter, bool keepOpenAfterScan, bool runTraversal, Action onEnter, Action? onAborted = null)
    {
        StopImmediate();

        var drive = driveLetter.TrimEnd('\\', '/').ToUpperInvariant();
        if (drive.Length == 1) drive += ":";
        var stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

        string dir = Path.Combine(Path.GetTempPath(), "JiaohaoOS");
        Directory.CreateDirectory(dir);
        string flag = Path.Combine(dir, "scan_enter.flag");
        string bat = Path.Combine(dir, "scan_gate.cmd");
        try { if (File.Exists(flag)) File.Delete(flag); } catch { /* ignore */ }

        // 纯 ASCII 批处理，避免不同控制台代码页下中文乱码；交互提示全部由主界面中文状态栏/日志呈现
        var sb = new StringBuilder();
        sb.AppendLine("@echo off");
        sb.AppendLine("chcp 65001 >nul");
        sb.AppendLine($"title JIAOHAO OS DISK SCAN :: {drive}  [WAIT ENTER]");
        sb.AppendLine("color 0B");
        sb.AppendLine("mode con cols=120 lines=30 >nul 2>nul");
        sb.AppendLine("echo.");
        sb.AppendLine("echo  ================================================================");
        sb.AppendLine("echo   JIAOHAO OS  /  SCAN CONFIRM WINDOW");
        sb.AppendLine("echo  ================================================================");
        sb.AppendLine($"echo   TARGET : {drive}\\");
        sb.AppendLine("echo   STEP   : ANY INPUT IS IGNORED  ^|  PRESS ENTER TO START SCAN");
        sb.AppendLine("echo   INPUT  : type anything or just press Enter, then scanning starts");
        sb.AppendLine("echo  ================================================================");
        sb.AppendLine("echo.");
        sb.AppendLine("set \"SCANINPUT=\"");
        sb.AppendLine("set /p \"SCANINPUT=  >> PRESS ENTER TO START SCAN : \"");
        sb.AppendLine("echo.");
        sb.AppendLine("echo  [ENTER RECEIVED]  STARTING DISK SCAN ...");
        sb.AppendLine($"echo GO> \"{flag}\"");
        if (runTraversal)
        {
            sb.AppendLine($"title JIAOHAO OS DISK SCAN :: {drive}  [LIVE TRAVERSAL]");
            sb.AppendLine("echo.");
            sb.AppendLine("echo  ================================================================");
            sb.AppendLine("echo   JIAOHAO OS  /  CMD DIRECTORY TRAVERSAL");
            sb.AppendLine("echo  ================================================================");
            sb.AppendLine($"echo   TARGET : {drive}\\");
            sb.AppendLine($"echo   START  : {stamp}");
            sb.AppendLine("echo   COMMAND: dir /s /a-d /-c");
            sb.AppendLine("echo   NOTE   : traversing directories, main UI statistics run in parallel...");
            sb.AppendLine("echo  ================================================================");
            sb.AppendLine("echo.");
            sb.AppendLine($"dir {drive}\\ /s /a-d /-c /-n");
            sb.AppendLine("echo.");
            sb.AppendLine("echo  ================================================================");
            sb.AppendLine("echo   [DIR TRAVERSAL FINISHED]");
            if (keepOpenAfterScan)
                sb.AppendLine("echo   [KEEP-OPEN MODE] close this window manually or type exit");
            else
                sb.AppendLine("echo   [AUTO-CLOSE] window closes after main UI statistics finish");
            sb.AppendLine("echo  ================================================================");
            sb.AppendLine("echo.");
            if (keepOpenAfterScan) sb.AppendLine("cmd /k");
        }
        else
        {
            sb.AppendLine("timeout /t 1 /nobreak >nul");
        }
        try { File.WriteAllText(bat, sb.ToString(), new UTF8Encoding(false)); }
        catch { return false; }

        var psi = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/c \"\"" + bat + "\"\"",
            UseShellExecute = false,
            CreateNoWindow = false,
            WindowStyle = ProcessWindowStyle.Normal
        };

        try
        {
            var proc = Process.Start(psi);
            if (proc is null) return false;
            lock (_gate) _process = proc;
            try { proc.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { /* process may have exited */ }

            // 置顶并定位到屏幕右侧，与扫描 CMD 过程窗口保持一致
            _ = Task.Run(async () =>
            {
                await Task.Delay(220);
                try
                {
                    IntPtr hwnd = IntPtr.Zero;
                    for (int attempt = 0; attempt < 14 && hwnd == IntPtr.Zero; attempt++)
                    {
                        if (!proc.HasExited)
                        {
                            proc.Refresh();
                            hwnd = proc.MainWindowHandle;
                        }
                        if (hwnd == IntPtr.Zero) hwnd = FindWindowByTitleContains("JIAOHAO OS DISK SCAN");
                        if (hwnd == IntPtr.Zero) await Task.Delay(180);
                    }
                    if (hwnd == IntPtr.Zero) return;
                    ShowWindow(hwnd, SW_SHOWNORMAL);
                    await Task.Delay(220);
                    double scale = 1.0;
                    try
                    {
                        uint dpi = GetDpiForWindow(hwnd);
                        if (dpi >= 96 && dpi <= 480) scale = dpi / 96.0;
                    }
                    catch { /* old system fallback 96 DPI */ }
                    double workL = 0, workT = 0, workR = 0, workB = 0;
                    IntPtr mon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                    var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                    if (mon != IntPtr.Zero && GetMonitorInfo(mon, ref mi))
                    {
                        workL = mi.rcWork.Left; workT = mi.rcWork.Top;
                        workR = mi.rcWork.Right; workB = mi.rcWork.Bottom;
                    }
                    else
                    {
                        var area = System.Windows.SystemParameters.WorkArea;
                        workL = area.Left * scale; workT = area.Top * scale;
                        workR = area.Right * scale; workB = area.Bottom * scale;
                    }
                    double workW = Math.Max(320, workR - workL);
                    double workH = Math.Max(240, workB - workT);
                    double targetW = 1096 * scale;
                    double targetH = 612 * scale;
                    double fit = Math.Min(1.0, Math.Min(workW * 0.94 / targetW, workH * 0.90 / targetH));
                    int w = Math.Max(420, (int)(targetW * fit));
                    int h = Math.Max(280, (int)(targetH * fit));
                    int x = (int)(workR - w - 24 * scale);
                    if (x < workL + 8) x = (int)(workL + 8);
                    int y = (int)(workT + 56 * scale);
                    if (y + h > workB - 8) y = (int)Math.Max(workT, workB - h - 8);
                    SetWindowPos(hwnd, HWND_TOPMOST, x, y, w, h, SWP_SHOWWINDOW);
                }
                catch { /* ignore positioning failure */ }
            });

            // 轮询回车标记文件：出现即触发开始扫描；进程提前退出则回调中止
            _gateCts = new CancellationTokenSource();
            var token = _gateCts.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    bool entered = false;
                    while (!token.IsCancellationRequested)
                    {
                        if (File.Exists(flag)) { entered = true; break; }
                        bool exited = false;
                        try { exited = proc.HasExited; } catch { exited = true; }
                        if (exited) break;
                        await Task.Delay(100, token);
                    }
                    if (token.IsCancellationRequested) return;
                    if (entered) { try { onEnter?.Invoke(); } catch { /* ignore */ } }
                    else { try { onAborted?.Invoke(); } catch { /* ignore */ } }
                }
                catch (OperationCanceledException) { }
                catch { /* ignore */ }
            });
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine("CMD gate launch failed: " + ex.Message);
            return false;
        }
    }

    /// <summary>主扫描结束后按延迟自动关闭 CMD；返回倒计时任务供 UI 显示。</summary>
    public void ScheduleAutoClose(int delaySeconds, Action<int>? onCountdown = null)
    {
        _closeCts?.Cancel();
        _closeCts = new CancellationTokenSource();
        var token = _closeCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                for (int i = delaySeconds; i > 0; i--)
                {
                    onCountdown?.Invoke(i);
                    await Task.Delay(1000, token);
                }
                onCountdown?.Invoke(0);
                if (!token.IsCancellationRequested) StopImmediate();
            }
            catch (OperationCanceledException) { }
        });
    }

    public void CancelCountdown() => _closeCts?.Cancel();

    public void CloseGracefully()
    {
        _closeCts?.Cancel();
        _gateCts?.Cancel();
        try
        {
            var proc = _process;
            if (proc is not null && !proc.HasExited)
            {
                if (!proc.CloseMainWindow())
                    proc.Kill(entireProcessTree: true);
            }
        }
        catch { /* ignore */ }
        finally { lock (_gate) _process = null; }
    }

    public void StopImmediate()
    {
        _closeCts?.Cancel();
        _gateCts?.Cancel();
        try
        {
            var proc = _process;
            if (proc is not null && !proc.HasExited)
                proc.Kill(entireProcessTree: true);
        }
        catch { /* ignore */ }
        finally { lock (_gate) _process = null; }
    }

    public void Dispose() => StopImmediate();

    private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const int SW_SHOWNORMAL = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int x, int y, int cx, int cy, uint uFlags);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    private static IntPtr FindWindowByTitleContains(string part)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd)) return true;
            var sb = new StringBuilder(256);
            if (GetWindowText(hWnd, sb, sb.Capacity) > 0 &&
                sb.ToString().Contains(part, StringComparison.OrdinalIgnoreCase))
            {
                found = hWnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
