using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using JiaohaoOS.Controls;
using JiaohaoOS.Models;
using JiaohaoOS.Services;

namespace JiaohaoOS;

public partial class MainWindow : Window
{
    private readonly DiskScanner _scanner = new();
    private readonly CmdScanner _cmd = new();
    private readonly SystemMetrics _metrics = new();
    private readonly StockSimulator _stocks = new();
    private CancellationTokenSource? _scanCts;
    private bool _isFullscreen = true;
    private bool _isScanning;
    private bool _flexMode = true; // 装逼模式默认常开
    private bool _muted;
    private bool _synthExpanded = true;
    private bool _systemVolumeBound;   // true = 控制 Windows 系统主音量；false = 降级控制背景音乐
    private bool _syncingSystemVolume;
    private double _bgmVolume = 0.55;
    private string _currentView = "disk";
    private readonly List<double> _cpuHistory = new(60);
    private readonly List<double> _memHistory = new(60);
    private readonly List<double> _netHistory = new(60);
    private string _selectedDrive = "";
    private readonly DispatcherTimer _uiTimer = new();
    private readonly DispatcherTimer _sweepTimer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromMilliseconds(50)
    };
    private double _sweepY = -160;
    private readonly List<Border> _driveButtons = new();
    private readonly Dictionary<string, ToggleButton> _navButtons = new();
    private DateTime _lastTopFileRender = DateTime.MinValue;
    private DateTime _lastMemoryTrim = DateTime.MinValue;
    private bool _waitingGate;
    private bool _stockLoggedIn;
    private string _stockAccount = "";
    private int _islandGen;
    private readonly DispatcherTimer _islandTimer = new(DispatcherPriority.Background);
    private long _lastMouseRainMs;

    public MainWindow()
    {
        InitializeComponent();
        _uiTimer.Interval = TimeSpan.FromSeconds(1);
        _uiTimer.Tick += OnUiTimerTick;
        _sweepTimer.Tick += OnSweepTick;
        _islandTimer.Tick += (_, _) =>
        {
            _islandTimer.Stop();
            HideDynamicIsland();
        };
        MusicService.StateChanged += OnMusicStateChanged;
        // 高频触控/鼠标移动节流到 ~33ms，避免每次移动都做坐标变换
        MouseMove += (_, e) =>
        {
            long now = Environment.TickCount64;
            if (now - _lastMouseRainMs < 33) return;
            _lastMouseRainMs = now;
            CodeRain.SetMouse(e.GetPosition(CodeRain));
        };
        MouseLeave += (_, _) => CodeRain.ResetMouse();
        StateChanged += OnWindowStateChanged;
        CodeRain.FpsUpdated += fps => StatFps.Text = $"FX {fps} FPS";
        _navButtons["disk"] = NavDisk;
        _navButtons["stocks"] = NavStocks;
        _navButtons["hardware"] = NavHardware;
        _navButtons["performance"] = NavPerformance;
        _navButtons["tools"] = NavTools;

        // ===== 音量合成器接线（全部为水平线性进度条） =====
        MasterSlider.ValueChanged += (_, _) => ApplyVolume(MasterSlider.Value);
        EqLow.ValueChanged += (_, _) => ApplyFaderGains();
        EqMid.ValueChanged += (_, _) => ApplyFaderGains();
        EqHi.ValueChanged += (_, _) => ApplyFaderGains();
        TrackSlider.UserChanged += (_, _) => SeekTrackFromSlider();
        VolumeSynth.MouseWheel += OnSynthWheel;
        VolumeSynth.SizeChanged += (_, _) => PositionMvpButton();
    }

    /// <summary>MVP 结算按钮始终悬浮在右下角合成器正上方（随合成器展开/收起与窗口尺寸动态定位）。</summary>
    private void PositionMvpButton()
    {
        try
        {
            double h = VolumeSynth.ActualHeight;
            if (double.IsNaN(h) || h < 20) h = 306;
            BtnMvp.Margin = new Thickness(0, 0, 22, 48 + h + 10);
        }
        catch { /* ignore */ }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        EnterFullscreen();
        PositionMvpButton();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(PositionMvpButton));
        // 启动阶段重活全部异步/延后：磁盘枚举放线程池，硬件/股票/工具视图首次进入时再建，
        // 系统音量绑定延后到首帧之后，避免低配机在转场瞬间卡顿。
        _ = LoadDrivesAsync();
        CmdDelayCombo.SelectedIndex = 2;
        _uiTimer.Start();
        AppendLog("系统就绪 · 原生 WPF 渲染引擎已启动");
        AppendLog("内存上限 200 MB · 代码雨 30 FPS 上限 · 冷启动 ≤ 1.5 s");
        if (Environment.GetEnvironmentVariable("JIAHAO_SAFE_MODE") == "1")
            AppendLog("安全模式：已跳过开场动画并启用软件渲染（上次开场异常自动恢复 / --safe-mode）");
        else if (Environment.GetEnvironmentVariable("JIAHAO_LOW_SPEC") == "1")
            AppendLog("低配优化：开场/主界面特效上限约 24 FPS（视觉效果不变 · 自动让帧）");
        OnRainDensity(null, null);

        // 装逼模式默认常开（启动静默应用，不播放提示音）；--normal 可关闭用于对比测试
        bool normalMode = Environment.GetCommandLineArgs().Any(a => a.Equals("--normal", StringComparison.OrdinalIgnoreCase));
        SetFlex(!normalMode, playSound: false, log: false);
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(InitSystemVolume));
        ApplyFaderGains();
        UpdateTrackChips();
        UpdateTrackDisplay();
        SynthViz.Active = true;
        SyncSynthState();
        AppendLog(_flexMode ? "装逼模式默认常开 · 霓虹粉主题 / 粒子与代码雨增强 / 同步音效"
                            : "已通过 --normal 关闭装逼模式（标准青霓主题）");
        if (MusicService.IsPlaying)
            AppendLog($"开机动画期间已自动播放背景音乐：{MusicService.CurrentTitle}（全程连续播放）");
        else
            AppendLog($"背景音乐：{MusicService.CurrentTitle}（{(MusicService.IsPaused ? "已暂停" : "待播放")}）");

        // 测试参数：--rain=0..3 可覆盖默认代码雨密度
        foreach (var arg in Environment.GetCommandLineArgs())
        {
            if (arg.StartsWith("--rain=", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(arg.AsSpan(7), out int d))
            {
                CodeRain.Density = d;
            }
            else if (arg.Equals("--auto-scan", StringComparison.OrdinalIgnoreCase))
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => OnStartScan(this, new RoutedEventArgs()));
            }
            else if (arg.StartsWith("--view=", StringComparison.OrdinalIgnoreCase))
            {
                var key = arg.AsSpan(7).ToString();
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Navigate(key));
            }
            else if (arg.Equals("--flex", StringComparison.OrdinalIgnoreCase))
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
                {
                    BtnFlex.IsChecked = true;
                    OnToggleFlex(this, new RoutedEventArgs());
                });
            }
            else if (arg.Equals("--spec", StringComparison.OrdinalIgnoreCase))
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
                    SpecOverlay.Visibility = Visibility.Visible);
            }
            else if (arg.StartsWith("--vol=", StringComparison.OrdinalIgnoreCase) &&
                     double.TryParse(arg.AsSpan(6), out double volArg))
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
                {
                    MasterSlider.Value = Math.Max(0, Math.Min(1, volArg));
                    ApplyVolume(MasterSlider.Value);
                    bool ok = SystemVolume.TryGet(out double rb, out bool rbm);
                    AppendLog(ok
                        ? $"VOL TEST set={MasterSlider.Value:F2} readback={rb:F2} muted={rbm} bound={_systemVolumeBound}"
                        : "VOL TEST 系统音量不可用");
                });
            }
        }
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _uiTimer.Stop();
        _sweepTimer.Stop();
        SynthViz.Active = false;
        _scanCts?.Cancel();
        _cmd.Dispose();
        MusicService.StateChanged -= OnMusicStateChanged;
        StateChanged -= OnWindowStateChanged;
    }

    /// <summary>最小化时暂停界面采样并主动收缩工作集，恢复后立即继续（后台扫描与音乐不受影响）。</summary>
    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        try
        {
            if (WindowState == WindowState.Minimized)
            {
                _lastMemoryTrim = DateTime.Now;
                GC.Collect(1, GCCollectionMode.Optimized, blocking: false, compacting: false);
                TrimWorkingSet();
            }
            else
            {
                _lastMemoryTrim = DateTime.Now;
            }
        }
        catch { /* ignore */ }
    }

    // ============ 全屏 / 窗口模式 ============
    private void EnterFullscreen()
    {
        _isFullscreen = true;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowState = WindowState.Maximized;
        BtnFullscreen.Content = "退出全屏";
        StatMode.Text = "● 全屏模式";
    }

    private void ExitFullscreen()
    {
        _isFullscreen = false;
        WindowStyle = WindowStyle.SingleBorderWindow;
        ResizeMode = ResizeMode.CanResize;
        WindowState = WindowState.Normal;
        Width = 1280;
        Height = 800;
        var area = SystemParameters.WorkArea;
        Left = Math.Max(0, (area.Width - Width) / 2 + area.Left);
        Top = Math.Max(0, (area.Height - Height) / 2 + area.Top);
        BtnFullscreen.Content = "进入全屏";
        StatMode.Text = "○ 窗口模式";
    }

    private void ToggleFullscreen()
    {
        if (_isFullscreen) ExitFullscreen(); else EnterFullscreen();
        AppendLog(_isFullscreen ? "已切换至全屏模式" : "已退出全屏，恢复窗口模式");
    }

    private void OnToggleFullscreen(object sender, RoutedEventArgs e) => ToggleFullscreen();

    private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { ToggleFullscreen(); return; }
        if (!_isFullscreen && e.ChangedButton == MouseButton.Left)
        {
            try { DragMove(); } catch { /* ignore */ }
        }
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnExit(object sender, RoutedEventArgs e) => Close();

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (CmdDelayCombo.IsDropDownOpen) return;

        if (e.Key == Key.Escape)
        {
            if (LoginOverlay.Visibility == Visibility.Visible)
            {
                LoginOverlay.Visibility = Visibility.Collapsed;
                e.Handled = true;
                return;
            }
            if (SpecOverlay.Visibility == Visibility.Visible)
            {
                SpecOverlay.Visibility = Visibility.Collapsed;
                e.Handled = true;
                return;
            }
            ToggleFullscreen();
            e.Handled = true;
        }
        else if (e.Key == Key.F11)
        {
            ToggleFullscreen();
            e.Handled = true;
        }
        else if (e.Key == Key.F5)
        {
            if (!_isScanning) OnStartScan(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.F1) { Navigate("disk"); e.Handled = true; }
        else if (e.Key == Key.F2) { Navigate("stocks"); e.Handled = true; }
        else if (e.Key == Key.F3) { Navigate("hardware"); e.Handled = true; }
        else if (e.Key == Key.F4) { Navigate("performance"); e.Handled = true; }
        else if (e.Key == Key.F6) { Navigate("tools"); e.Handled = true; }
        else if (e.Key == Key.M && Keyboard.Modifiers == ModifierKeys.Control)
        {
            OnToggleBgm(sender, e);
            e.Handled = true;
        }
    }

    // ============ 规格说明 ============
    private void OnToggleSpec(object sender, RoutedEventArgs e)
    {
        SpecOverlay.Visibility = SpecOverlay.Visibility == Visibility.Visible
            ? Visibility.Collapsed : Visibility.Visible;
    }

    // ============ 代码雨密度 ============
    private void OnRainDensity(object? sender, RoutedEventArgs? e)
    {
        if (sender is ToggleButton btn && int.TryParse(btn.Tag?.ToString(), out int density))
        {
            foreach (var child in ((Panel)btn.Parent).Children)
                if (child is ToggleButton tb) tb.IsChecked = tb == btn;
            CodeRain.Density = density;
            AppendLog($"代码雨密度：{btn.Content}");
        }
        else
        {
            CodeRain.Density = 3;
        }
    }

    // ============ 盘符列表（后台枚举，不阻塞 UI 线程） ============
    private async Task LoadDrivesAsync()
    {
        IReadOnlyList<DriveEntry> drives;
        try { drives = await Task.Run(DriveInfoService.GetDrives); }
        catch { drives = Array.Empty<DriveEntry>(); }
        if (!IsLoaded) return;
        BuildDriveList(drives);
    }

    private void BuildDriveList(IReadOnlyList<DriveEntry> drives)
    {
        if (DriveList is null) return;
        DriveList.Children.Clear();
        _driveButtons.Clear();
        if (drives.Count == 0)
        {
            AppendLog("未检测到可用的就绪磁盘");
            return;
        }

        foreach (var d in drives)
        {
            var btn = new Border
            {
                Tag = d.Name,
                Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(10, 9, 10, 9),
                Cursor = System.Windows.Input.Cursors.Hand,
                Background = new SolidColorBrush(Color.FromArgb(0xFF, 0x10, 0x1B, 0x28)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0x1B, 0x2E, 0x40)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9)
            };
            btn.MouseLeftButtonUp += (_, _) => SelectDrive(d.Name);

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = System.Windows.GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = System.Windows.GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = System.Windows.GridLength.Auto });

            var line1 = new Grid();
            line1.ColumnDefinitions.Add(new ColumnDefinition { Width = new System.Windows.GridLength(1, System.Windows.GridUnitType.Star) });
            line1.ColumnDefinitions.Add(new ColumnDefinition { Width = System.Windows.GridLength.Auto });
            var nameText = new TextBlock
            {
                Text = d.DisplayName,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI")
            };
            Grid.SetColumn(nameText, 0);
            var fsText = new TextBlock
            {
                Text = d.FileSystem,
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x8A, 0xA3, 0xB8)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            Grid.SetColumn(fsText, 1);
            line1.Children.Add(nameText);
            line1.Children.Add(fsText);
            Grid.SetRow(line1, 0);

            double ratio = Math.Max(0, Math.Min(1, d.UsedRatio));
            var barBg = new Border
            {
                Height = 5,
                Margin = new Thickness(0, 7, 0, 5),
                CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(Color.FromArgb(0xFF, 0x1C, 0x30, 0x42))
            };
            var barFg = new Border
            {
                Width = Math.Max(4, ratio * 224),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(3),
                Background = new LinearGradientBrush(
                    Color.FromArgb(0xFF, 0x22, 0xD3, 0xEE),
                    Color.FromArgb(0xFF, 0x34, 0xD3, 0x99),
                    new Point(0, 0), new Point(1, 0))
            };
            barBg.Child = barFg;
            Grid.SetRow(barBg, 1);

            var line2 = new TextBlock
            {
                Text = $"已用 {DriveInfoService.FormatBytes(d.UsedBytes)}  /  共 {DriveInfoService.FormatBytes(d.TotalBytes)}",
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x6D, 0x88, 0x9D))
            };
            Grid.SetRow(line2, 2);

            grid.Children.Add(line1);
            grid.Children.Add(barBg);
            grid.Children.Add(line2);
            btn.Child = grid;
            DriveList.Children.Add(btn);
            _driveButtons.Add(btn);
        }

        SelectDrive(drives[0].Name);
    }

    private void SelectDrive(string name)
    {
        _selectedDrive = name;
        foreach (var b in _driveButtons)
        {
            bool selected = Equals(b.Tag, name);
            b.BorderBrush = new SolidColorBrush(selected
                ? Color.FromArgb(0xFF, 0x22, 0xD3, 0xEE)
                : Color.FromArgb(0xFF, 0x1B, 0x2E, 0x40));
            b.Background = new SolidColorBrush(selected
                ? Color.FromArgb(0xFF, 0x11, 0x2C, 0x3C)
                : Color.FromArgb(0xFF, 0x10, 0x1B, 0x28));
        }
        TopStatus.Text = $"目标 {name}\\ · 就绪";
    }

    // ============ 扫描流程 ============
    private void OnStartScan(object sender, RoutedEventArgs e)
    {
        if (_isScanning || _waitingGate || string.IsNullOrEmpty(_selectedDrive)) return;

        // 第一步：弹出 CMD 确认窗口（不校验输入内容，按回车即启动扫盘）
        _waitingGate = true;
        BtnScan.IsEnabled = false;
        BtnCancel.IsEnabled = true;
        StatusDot.Fill = (Brush)FindResource("Amber");
        TopStatus.Text = $"等待 CMD 回车启动扫描 {_selectedDrive}\\ ...";
        KpiCmd.Text = "CMD 等待回车";
        CurrentPath.Text = "请在 CMD 窗口按回车（Enter）启动扫盘 · 不校验输入内容";
        AppendLog($"已弹出 CMD 确认窗口：按回车开始扫描 {_selectedDrive}\\（任意输入均可）");

        var driveForCmd = _selectedDrive;
        var keepOpen = KeepCmdOpen.IsChecked == true;
        var runTraversal = OpenCmdOnScan.IsChecked == true;
        bool started = _cmd.StartEnterGate(driveForCmd, keepOpen, runTraversal,
            onEnter: () => Dispatcher.BeginInvoke(new Action(BeginScanAfterGate)),
            onAborted: () => Dispatcher.BeginInvoke(new Action(OnScanGateAborted)));
        if (!started) BeginScanAfterGate(); // CMD 无法启动时不阻塞：直接进入扫描
    }

    /// <summary>用户直接关闭 CMD 确认窗口（未按回车）：扫描不启动，UI 恢复可重试状态。</summary>
    private void OnScanGateAborted()
    {
        if (!_waitingGate) return;
        _waitingGate = false;
        BtnScan.IsEnabled = true;
        BtnCancel.IsEnabled = false;
        StatusDot.Fill = (Brush)FindResource("Rose");
        TopStatus.Text = "已关闭 CMD 确认窗口 · 扫描未启动";
        KpiCmd.Text = "CMD 已关闭";
        CurrentPath.Text = "扫描未启动 · 点击「开始扫盘」重新弹出 CMD 回车确认";
        AppendLog("CMD 确认窗口已关闭 · 未启动扫描");
    }

    /// <summary>用户在 CMD 确认窗口按回车（任意输入均可）后，主机开始正式扫描。</summary>
    private async void BeginScanAfterGate()
    {
        if (!_waitingGate || _isScanning || string.IsNullOrEmpty(_selectedDrive)) return;
        _waitingGate = false;
        var openCmd = OpenCmdOnScan.IsChecked == true;

        _isScanning = true;
        _scanCts?.Cancel();
        _scanCts = new CancellationTokenSource();
        var token = _scanCts.Token;

        BtnScan.IsEnabled = false;
        BtnCancel.IsEnabled = true;
        StatusDot.Fill = (Brush)FindResource("Amber");
        TopStatus.Text = $"正在扫描 {_selectedDrive}\\ ...";
        KpiCmd.Text = openCmd ? "CMD 运行中" : "CMD 已关闭";
        BtnCloseCmd.IsEnabled = openCmd;
        CurrentPath.Text = "初始化遍历...";
        AppendLog($"已按回车确认 · 开始扫描 {_selectedDrive}\\");
        if (openCmd) AppendLog("CMD 窗口正在执行 dir /s /a-d /-c 目录遍历");

        StartSweep();

        var progress = new Progress<ProgressInfo>(RenderProgress);
        ScanSnapshot result;
        try
        {
            result = await _scanner.ScanAsync(_selectedDrive + "\\", progress, token);
        }
        catch (Exception ex)
        {
            result = new ScanSnapshot { Target = _selectedDrive, Error = ex.Message };
        }

        StopSweep();
        _isScanning = false;
        BtnScan.IsEnabled = true;
        BtnCancel.IsEnabled = false;

        if (result.Cancelled)
        {
            StatusDot.Fill = (Brush)FindResource("Rose");
            TopStatus.Text = "扫描已取消";
            AppendLog($"扫描已取消 · 已统计 {result.Files:N0} 个文件");
            _cmd.StopImmediate();
            BtnCloseCmd.IsEnabled = false;
            return;
        }

        if (result.Error is not null)
        {
            StatusDot.Fill = (Brush)FindResource("Rose");
            TopStatus.Text = "扫描出错";
            AppendLog("错误：" + result.Error);
        }
        else
        {
            StatusDot.Fill = (Brush)FindResource("Mint");
            TopStatus.Text = $"扫描完成 · {result.Files:N0} 个文件 · {result.ElapsedSeconds:F1}s";
            AppendLog($"扫描完成：{result.Files:N0} 文件 / {result.Directories:N0} 目录 / " +
                      $"{DriveInfoService.FormatBytes(result.TotalBytes)} / {result.ElapsedSeconds:F1} s");
            CurrentPath.Text = "扫描完成 · " + result.Target;
        }

        RenderProgress(new ProgressInfo
        {
            Files = result.Files, Directories = result.Directories, TotalBytes = result.TotalBytes,
            ElapsedSeconds = result.ElapsedSeconds, BytesPerSecond = result.BytesPerSecond,
            CurrentPath = CurrentPath.Text, TopFiles = result.TopFiles,
            TopTypes = result.TopTypes, RateHistory = result.RateHistory
        });

        // CMD 关闭策略：默认延迟自动关闭；保持打开模式则留给手动关闭
        if (OpenCmdOnScan.IsChecked == true)
        {
            if (KeepCmdOpen.IsChecked == true)
            {
                KpiCmd.Text = "CMD 保持打开（手动关闭）";
                AppendLog("CMD 窗口保持打开，请手动关闭或点击「关闭 CMD」");
            }
            else
            {
                int delay = CmdDelayCombo.SelectedIndex switch { 0 => 1, 1 => 2, 2 => 3, 3 => 5, _ => 10 };
                KpiCmd.Text = $"CMD {delay}s 后自动关闭";
                _cmd.ScheduleAutoClose(delay, s =>
                {
                    KpiCmd.Text = s > 0 ? $"CMD {s}s 后自动关闭" : "CMD 已关闭";
                    if (s == 0) BtnCloseCmd.IsEnabled = false;
                });
            }
        }
    }

    private void OnCancelScan(object sender, RoutedEventArgs e)
    {
        if (_waitingGate)
        {
            _waitingGate = false;
            _cmd.StopImmediate();
            BtnScan.IsEnabled = true;
            BtnCancel.IsEnabled = false;
            StatusDot.Fill = (Brush)FindResource("Rose");
            TopStatus.Text = "已取消扫描 · CMD 确认窗口已关闭";
            KpiCmd.Text = "CMD 已关闭";
            AppendLog("已取消 CMD 回车等待");
            return;
        }
        if (!_isScanning) return;
        _scanCts?.Cancel();
        _cmd.StopImmediate();
        BtnCloseCmd.IsEnabled = false;
        KpiCmd.Text = "CMD 已终止";
        AppendLog("已请求取消扫描并终止 CMD 进程树");
    }

    private void OnCloseCmd(object sender, RoutedEventArgs e)
    {
        _cmd.CloseGracefully();
        BtnCloseCmd.IsEnabled = false;
        KpiCmd.Text = "CMD 已关闭";
        AppendLog("已手动关闭 CMD 窗口");
    }

    // ============ UI 渲染（100ms 合并回调） ============
    private void RenderProgress(ProgressInfo p)
    {
        KpiFiles.Text = p.Files.ToString("N0");
        KpiBytes.Text = DriveInfoService.FormatBytes(p.TotalBytes);
        KpiDirs.Text = p.Directories.ToString("N0");
        KpiElapsed.Text = $"耗时 {p.ElapsedSeconds:F1} s";
        KpiRate.Text = DriveInfoService.FormatRate(p.BytesPerSecond);
        if (!string.IsNullOrEmpty(p.CurrentPath)) CurrentPath.Text = p.CurrentPath;

        if (p.TopTypes.Count > 0)
        {
            var ratios = new List<double>();
            for (int i = 0; i < Math.Min(6, p.TopTypes.Count); i++) ratios.Add(p.TopTypes[i].Ratio);
            Donut.Segments = ratios;
            DonutCenter.Text = DriveInfoService.FormatBytes(p.TotalBytes);
            DonutSub.Text = $"{p.TopTypes.Count} 类扩展名";
            RenderTypeBars(p.TopTypes);
        }

        RateChart.Samples = p.RateHistory;

        if ((DateTime.Now - _lastTopFileRender).TotalMilliseconds > 280 || p.TopFiles.Count == 0)
        {
            _lastTopFileRender = DateTime.Now;
            RenderTopFiles(p.TopFiles);
        }
    }

    private void RenderTypeBars(IReadOnlyList<TypeStat> types)
    {
        TypeBars.Children.Clear();
        double maxBytes = types.Count > 0 ? Math.Max(1, types[0].Bytes) : 1;
        for (int i = 0; i < Math.Min(6, types.Count); i++)
        {
            var t = types[i];
            var color = DonutChart.GetSegmentColor(i);
            var row = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new System.Windows.GridLength(78) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new System.Windows.GridLength(1, System.Windows.GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new System.Windows.GridLength(96) });

            var ext = new TextBlock
            {
                Text = t.Extension.Length > 10 ? t.Extension[..10] : t.Extension,
                FontSize = 11.5,
                Foreground = new SolidColorBrush(color),
                FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(ext, 0);

            var track = new Border
            {
                Height = 8,
                Margin = new Thickness(4, 0, 12, 0),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(Color.FromArgb(0xFF, 0x16, 0x27, 0x37)),
                VerticalAlignment = VerticalAlignment.Center
            };
            track.Child = new Border
            {
                Width = Math.Max(2, (t.Bytes / maxBytes) * 640),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(color)
            };
            Grid.SetColumn(track, 1);

            var info = new TextBlock
            {
                Text = $"{t.Ratio * 100:F1}%  {DriveInfoService.FormatBytes(t.Bytes)}",
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x8A, 0xA3, 0xB8)),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(info, 2);

            row.Children.Add(ext);
            row.Children.Add(track);
            row.Children.Add(info);
            TypeBars.Children.Add(row);
        }
    }

    private void RenderTopFiles(IReadOnlyList<FileEntry> files)
    {
        TopFileList.Children.Clear();
        if (files.Count == 0)
        {
            TopFileList.Children.Add(new TextBlock
            {
                Text = "扫描后显示占用最大的文件...",
                Style = (Style)FindResource("Caption"),
                Margin = new Thickness(0, 28, 0, 0),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            });
            return;
        }
        for (int i = 0; i < files.Count; i++)
        {
            var f = files[i];
            var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new System.Windows.GridLength(26) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new System.Windows.GridLength(1, System.Windows.GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new System.Windows.GridLength(92) });

            var idx = new TextBlock
            {
                Text = $"{i + 1:D2}",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x22, 0xD3, 0xEE)),
                FontFamily = new FontFamily("Cascadia Mono, Consolas")
            };
            Grid.SetColumn(idx, 0);

            var name = new TextBlock
            {
                Text = f.Name,
                FontSize = 11.5,
                Foreground = Brushes.White,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = f.Path
            };
            Grid.SetColumn(name, 1);

            var size = new TextBlock
            {
                Text = DriveInfoService.FormatBytes(f.Size),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x34, 0xD3, 0x99)),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                FontFamily = new FontFamily("Cascadia Mono, Consolas")
            };
            Grid.SetColumn(size, 2);

            row.Children.Add(idx);
            row.Children.Add(name);
            row.Children.Add(size);
            TopFileList.Children.Add(row);
        }
    }

    private void AppendLog(string message)
    {
        var line = new TextBlock
        {
            Text = $"[{DateTime.Now:HH:mm:ss}]  {message}",
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x8A, 0xA3, 0xB8)),
            FontFamily = new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 5)
        };
        LogList.Children.Add(line);
        while (LogList.Children.Count > 40) LogList.Children.RemoveAt(0);
        LogScroll.ScrollToEnd();
    }

    // ============ 扫描光带动效（低优先级 20 FPS，一次性扫过） ============
    private void StartSweep()
    {
        _sweepY = -160;
        SweepTransform.Y = _sweepY;
        ScanSweep.Opacity = 0.45;
        _sweepTimer.Start();
    }

    private void OnSweepTick(object? sender, EventArgs e)
    {
        _sweepY += Math.Max(18, ActualHeight / 45.0);
        SweepTransform.Y = _sweepY;
        if (_sweepY > ActualHeight + 40)
        {
            _sweepTimer.Stop();
            ScanSweep.Opacity = 0;
        }
    }

    private void StopSweep()
    {
        _sweepTimer.Stop();
        ScanSweep.Opacity = 0;
    }

    private void OnUiTimerTick(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized) return; // 最小化时不刷 UI、不采样，恢复后立即继续
        try
        {
            using var proc = Process.GetCurrentProcess();
            double mb = proc.WorkingSet64 / 1024.0 / 1024.0;
            StatMemory.Text = $"MEM {mb:F0} MB / 200 MB 上限";
            // 主动内存保护：>155 MB 起每 12 s 非阻塞回收 1 代并收缩工作集（低配机更省内存）；>200 MB 额外降密度
            if (mb > 155 && (DateTime.Now - _lastMemoryTrim).TotalSeconds > 12)
            {
                _lastMemoryTrim = DateTime.Now;
                if (mb > 200 && CodeRain.Density > 1) CodeRain.Density = 1;
                // 低配机友好：1 代非阻塞回收 + 收缩工作集，避免 compacting GC 长停顿
                GC.Collect(1, GCCollectionMode.Optimized, blocking: false, compacting: false);
                TrimWorkingSet();
            }
        }
        catch { StatMemory.Text = "MEM -- MB"; }
        StatTime.Text = DateTime.Now.ToString("HH:mm:ss");
        UpdateTrackDisplay();
        SyncSystemVolume();

        // 1Hz 轻量采样（保证切换视图时曲线已有历史），行情/硬件实时仅在对应页可见时刷新
        SamplePerformance();
        if (_currentView == "stocks" && StockAutoRefresh.IsChecked == true) UpdateStocks();
        else if (_currentView == "hardware") SampleHardwareLive();
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);

    /// <summary>转场结束后非阻塞回收开场缓存并收缩工作集（不暂停 UI 线程，避免低配机卡顿）。</summary>
    internal static void ReleaseSplashMemoryNonBlocking()
    {
        try
        {
            GC.Collect(1, GCCollectionMode.Optimized, blocking: false, compacting: false);
            TrimWorkingSet();
        }
        catch { /* ignore */ }
    }

    internal static void ReleaseSplashMemory() => ReleaseSplashMemoryNonBlocking();

    private static void TrimWorkingSet()
    {
        try
        {
            using var proc = Process.GetCurrentProcess();
            SetProcessWorkingSetSize(proc.Handle, new IntPtr(-1), new IntPtr(-1));
        }
        catch { /* ignore */ }
    }

    // ============ 模块导航与多层动画切换 ============
    private static readonly Dictionary<string, string> ViewDescriptions = new()
    {
        ["disk"] = "真实磁盘扫描 · CMD 过程窗口 · 大文件追踪",
        ["stocks"] = "美股模拟行情 · 纳指与个股日 K 线 · 自选股",
        ["hardware"] = "静态硬件信息 + CPU/内存/GPU/电池/磁盘实时监控",
        ["performance"] = "CPU / 内存 / 网络实时采样与曲线",
        ["tools"] = "白名单快捷工具启动器"
    };

    private void OnNavigate(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton tb && tb.Tag is string key) Navigate(key);
    }

    private void Navigate(string key)
    {
        if (!_navButtons.ContainsKey(key) || key == _currentView) return;
        SoundEngine.Play(SoundEngine.Kind.Switch, _flexMode);

        var prev = FindName("View" + char.ToUpper(_currentView[0]) + _currentView[1..]) as FrameworkElement;
        var next = FindName("View" + char.ToUpper(key[0]) + key[1..]) as FrameworkElement;
        if (prev is not null) prev.Visibility = Visibility.Collapsed;
        if (next is not null)
        {
            next.Visibility = Visibility.Visible;
            double dur = _flexMode ? 0.55 : 0.26;
            next.Opacity = 0;
            next.RenderTransform = new TranslateTransform(_flexMode ? 48 : 24, 0);
            next.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(dur)));
            ((TranslateTransform)next.RenderTransform).BeginAnimation(
                TranslateTransform.XProperty,
                new DoubleAnimation(_flexMode ? 48 : 24, 0, TimeSpan.FromSeconds(dur))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                });
        }

        // 层 1：光带扫过；层 2：旧视图收起；层 3：新视图错层滑入
        StartSweep();

        bool disk = key == "disk";
        SideCol.Width = disk ? new GridLength(272) : new GridLength(0);
        DiskSidePanel.Visibility = disk ? Visibility.Visible : Visibility.Collapsed;
        foreach (var kv in _navButtons) kv.Value.IsChecked = kv.Key == key;
        _currentView = key;
        ModuleHint.Text = ViewDescriptions[key];
        TopStatus.Text = $"{ViewDescriptions[key]}";
        AppendLog($"切换模块 → {ViewDescriptions[key]}");
        if (key == "hardware") { InitHardwareCards(); SampleHardwareLive(); GpuMonitor.RefreshAsync(); }
        if (key == "stocks")
        {
            UpdateStocks();
            // 进入股票界面时若尚未登录，立即弹出股票登录
            if (!_stockLoggedIn) OpenStockLogin();
        }
        if (key == "performance") SamplePerformance();
        if (key == "tools" && ToolGrid.Children.Count == 0) InitTools(); // 懒加载，降低启动开销
    }

    // ============ 股票账户登录 + 灵动岛提示 ============
    private void OnOpenStockLogin(object sender, RoutedEventArgs e) => OpenStockLogin();

    /// <summary>显示股票登录弹层（进入股票界面时自动弹出；已登录时也可点击「切换账户」再次打开）。</summary>
    private void OpenStockLogin()
    {
        LoginAccount.Text = _stockLoggedIn ? _stockAccount : "";
        LoginPassword.Password = "";
        LoginOverlay.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            try { LoginAccount.Focus(); Keyboard.Focus(LoginAccount); } catch { /* ignore */ }
        }));
    }

    private void OnCloseStockLogin(object sender, RoutedEventArgs e) => LoginOverlay.Visibility = Visibility.Collapsed;

    private void OnLoginInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; ConfirmStockLogin(); }
    }

    private void OnLoginPasswordKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; ConfirmStockLogin(); }
    }

    private void OnConfirmStockLogin(object sender, RoutedEventArgs e) => ConfirmStockLogin();

    /// <summary>不校验账户名与密码：任意输入（含留空）均可登录成功并弹出灵动岛提示。</summary>
    private void ConfirmStockLogin()
    {
        string account = (LoginAccount.Text ?? "").Trim();
        if (account.Length == 0) account = "嘉豪";
        if (account.Length > 24) account = account[..24];
        _stockLoggedIn = true;
        _stockAccount = account;
        LoginOverlay.Visibility = Visibility.Collapsed;
        StockLoginStatus.Text = $"● 已登录：{account}";
        StockLoginStatus.Foreground = (Brush)FindResource("Mint");
        BtnStockLogin.Content = "切换账户";
        AppendLog($"股票登录成功：{account}（未校验账户名与密码）");
        ShowDynamicIsland(account);
    }

    private void ShowDynamicIsland(string account)
    {
        int gen = ++_islandGen;
        IslandText.Text = $"{account} 账户登录成功";
        DynamicIsland.Visibility = Visibility.Visible;
        DynamicIsland.BeginAnimation(OpacityProperty, null);
        IslandShift.BeginAnimation(TranslateTransform.YProperty, null);
        IslandScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        IslandScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        DynamicIsland.Opacity = 0;
        IslandShift.Y = -32;
        IslandScale.ScaleX = 0.72;
        IslandScale.ScaleY = 0.72;
        var dur = TimeSpan.FromMilliseconds(320);
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        DynamicIsland.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = ease });
        IslandShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-32, 0, dur) { EasingFunction = ease });
        IslandScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.72, 1.0, dur) { EasingFunction = ease });
        IslandScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.72, 1.0, dur) { EasingFunction = ease });
        _islandTimer.Stop();
        _islandTimer.Interval = TimeSpan.FromMilliseconds(3600);
        _islandTimer.Start();
        _ = gen;
    }

    private void HideDynamicIsland()
    {
        int gen = _islandGen;
        var dur = TimeSpan.FromMilliseconds(260);
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(1, 0, dur) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            if (gen != _islandGen) return;
            DynamicIsland.Visibility = Visibility.Collapsed;
            DynamicIsland.Opacity = 0;
        };
        DynamicIsland.BeginAnimation(OpacityProperty, fade);
        IslandShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -18, dur) { EasingFunction = ease });
    }

    // ============ 装逼模式（默认常开，可手动关闭） ============
    private void OnToggleFlex(object sender, RoutedEventArgs e)
        => SetFlex(BtnFlex.IsChecked == true, playSound: true, log: true);

    private void SetFlex(bool on, bool playSound, bool log)
    {
        _flexMode = on;
        if (BtnFlex.IsChecked != on) BtnFlex.IsChecked = on;
        CodeRain.FlexMode = on;

        var accentColor = on
            ? Color.FromArgb(0xFF, 0xFF, 0x6E, 0xC8)
            : Color.FromArgb(0xFF, 0x22, 0xD3, 0xEE);
        Application.Current.Resources["Cyan"] = new SolidColorBrush(accentColor);
        StatExtra.Text = on ? "✦ 装逼模式 · FULL" : "";

        // 线性进度条随主题换色（进度终点色：正常为玫红，装逼模式为紫罗兰）
        var accentEnd = on
            ? Color.FromArgb(0xFF, 0x8B, 0x5C, 0xF6)
            : Color.FromArgb(0xFF, 0xFB, 0x71, 0x85);
        foreach (var slider in new[] { MasterSlider, TrackSlider, EqLow, EqMid, EqHi })
        {
            slider.Accent = accentColor;
            slider.AccentEnd = accentEnd;
        }

        if (playSound) SoundEngine.Play(on ? SoundEngine.Kind.FlexOn : SoundEngine.Kind.FlexOff, on);
        if (log) AppendLog(on ? "装逼模式已开启 · 霓虹/粒子/动画/音效全面放大" : "装逼模式已关闭 · 恢复标准青霓主题");
    }

    // ============ 背景音乐（应用级 MusicService：随开机动画播放，双曲目切换） ============
    private void OnMusicStateChanged()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(OnMusicStateChanged));
            return;
        }
        UpdateTrackChips();
        UpdateTrackDisplay();
        SyncSynthState();
    }

    private void UpdateTrackChips()
    {
        if (TrackBtn0 is not null) TrackBtn0.IsChecked = MusicService.CurrentTrack == 0;
        if (TrackBtn1 is not null) TrackBtn1.IsChecked = MusicService.CurrentTrack == 1;
    }

    private void SelectTrackByIndex(int index)
    {
        if (index == MusicService.CurrentTrack && MusicService.HasSource)
        {
            UpdateTrackChips();
            return;
        }
        bool wasPlaying = MusicService.IsPlaying;
        bool wasPaused = MusicService.IsPaused;
        if (MusicService.LoadTrack(index, play: wasPlaying, keepPausedState: wasPaused))
        {
            SoundEngine.Play(SoundEngine.Kind.Click, _flexMode);
            AppendLog($"切换曲目：{MusicService.Tracks[index].Title}（{(wasPlaying ? "保持播放" : wasPaused ? "保持暂停" : "待播放")}）");
        }
        else
        {
            UpdateTrackChips();
            AppendLog("背景音乐资源不可用");
        }
    }

    private void OnSelectTrack(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton tb || !int.TryParse(tb.Tag?.ToString(), out int idx)) return;
        SelectTrackByIndex(idx);
    }

    private void OnToggleBgm(object sender, RoutedEventArgs e)
    {
        MusicService.TogglePlayPause();
        if (MusicService.IsPlaying)
        {
            BtnBgm.IsChecked = true;
            BtnBgm.Content = "♫ 暂停音乐";
            SoundEngine.Play(SoundEngine.Kind.Click, _flexMode);
            AppendLog($"已播放背景音乐《{MusicService.CurrentTitle}》");
        }
        else
        {
            BtnBgm.IsChecked = false;
            BtnBgm.Content = "♫ 播放音乐";
            AppendLog("背景音乐已暂停（Ctrl+M 可切换）");
        }
        SyncSynthState();
    }

    // ============ 右下角 VOLUME SYNTH（全部水平线性进度条） ============
    /// <summary>优先绑定 Windows 系统主音量；无音频设备时降级为控制背景音乐音量。</summary>
    private void InitSystemVolume()
    {
        if (SystemVolume.TryGet(out double systemVol, out bool systemMuted))
        {
            _systemVolumeBound = true;
            _syncingSystemVolume = true;
            MasterSlider.Value = systemVol;
            _syncingSystemVolume = false;
            _bgmVolume = systemVol;
            _muted = systemMuted;
            MusicService.Volume = 1.0;
            MusicService.IsMuted = false;
            SynthVolText.Text = $"{_bgmVolume * 100:F0}%";
            SynthViz.Level = _bgmVolume;
            BtnSynthMute.Content = _muted ? "取消静音" : "静音";
            SyncSynthState();
            AppendLog($"SYSTEM VOLUME 已绑定 Windows 系统主音量（当前 {_bgmVolume * 100:F0}%{(systemMuted ? " · 系统已静音" : "")}）");
        }
        else
        {
            _systemVolumeBound = false;
            ApplyVolume(MasterSlider.Value);
            AppendLog("未检测到系统音频输出设备，音量条降级为控制背景音乐音量");
        }
    }

    /// <summary>每帧读取系统音量，保持外部改音量时界面同步（如音量热键）。</summary>
    private void SyncSystemVolume()
    {
        if (!_systemVolumeBound || MasterSlider.IsDragging) return;
        if (!SystemVolume.TryGet(out double v, out bool m)) return;
        if (Math.Abs(v - MasterSlider.Value) > 0.008)
        {
            _syncingSystemVolume = true;
            MasterSlider.Value = v;
            _syncingSystemVolume = false;
            _bgmVolume = v;
            SynthVolText.Text = $"{v * 100:F0}%";
            SynthViz.Level = v;
        }
        if (m != _muted)
        {
            _muted = m;
            BtnSynthMute.Content = _muted ? "取消静音" : "静音";
            SyncSynthState();
        }
    }

    private void ApplyVolume(double value)
    {
        _bgmVolume = Math.Max(0, Math.Min(1, value));
        if (_systemVolumeBound)
        {
            if (!_syncingSystemVolume)
            {
                SystemVolume.TrySet(_bgmVolume);
                // 与系统音量键一致：调高音量时自动解除系统静音
                if (_muted && _bgmVolume > 0)
                {
                    _muted = false;
                    SystemVolume.TrySetMute(false);
                    BtnSynthMute.Content = "静音";
                    SyncSynthState();
                }
            }
        }
        else
        {
            MusicService.Volume = _bgmVolume;
            MusicService.IsMuted = _muted;
        }
        SynthVolText.Text = $"{_bgmVolume * 100:F0}%";
        SynthViz.Level = _bgmVolume;
    }

    private void ApplyFaderGains()
    {
        SynthViz.Bass = EqLow.Value;
        SynthViz.Mid = EqMid.Value;
        SynthViz.Treble = EqHi.Value;
        EqLowVal.Text = $"{EqLow.Value * 100:F0}";
        EqMidVal.Text = $"{EqMid.Value * 100:F0}";
        EqHiVal.Text = $"{EqHi.Value * 100:F0}";
    }

    private void SeekTrackFromSlider()
    {
        MusicService.Seek(TrackSlider.Value);
        UpdateTrackDisplay();
    }

    private void UpdateTrackDisplay()
    {
        var durOpt = MusicService.Duration;
        if (durOpt is null)
        {
            SynthTimeText.Text = "00:00 / 00:00";
            return;
        }
        var dur = durOpt.Value;
        var pos = MusicService.Position;
        SynthTimeText.Text = $"{FormatTime(pos)} / {FormatTime(dur)}";
        if (!TrackSlider.IsDragging && dur.TotalSeconds > 0)
        {
            double ratio = Math.Max(0, Math.Min(1, pos.TotalSeconds / dur.TotalSeconds));
            if (TrackSlider.Value != ratio) TrackSlider.Value = ratio;
        }
    }

    private static string FormatTime(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:D2}:{t.Seconds:D2}" : $"{t.Minutes:D2}:{t.Seconds:D2}";

    private void OnSynthWheel(object sender, MouseWheelEventArgs e)
    {
        MasterSlider.Value += e.Delta > 0 ? 0.05 : -0.05;
        e.Handled = true;
    }

    private void OnSynthPlay(object sender, RoutedEventArgs e)
    {
        OnToggleBgm(sender, e);
    }

    private void OnSynthMute(object sender, RoutedEventArgs e)
    {
        _muted = !_muted;
        if (_systemVolumeBound) SystemVolume.TrySetMute(_muted);
        else MusicService.IsMuted = _muted;
        BtnSynthMute.Content = _muted ? "取消静音" : "静音";
        SyncSynthState();
        SoundEngine.Play(SoundEngine.Kind.Click, _flexMode);
        AppendLog(_muted ? "系统已静音" : "已取消系统静音");
    }

    private void OnToggleSynth(object sender, RoutedEventArgs e)
    {
        _synthExpanded = !_synthExpanded;
        SynthBody.Visibility = _synthExpanded ? Visibility.Visible : Visibility.Collapsed;
        BtnSynthCollapse.Content = _synthExpanded ? "▾" : "▸";
        VolumeSynth.Width = _synthExpanded ? 326 : double.NaN;
        SynthShadow.Visibility = _synthExpanded ? Visibility.Visible : Visibility.Collapsed;
        SynthViz.Active = _synthExpanded;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(PositionMvpButton));
        AppendLog(_synthExpanded ? "音量合成器已展开" : "音量合成器已收起");
    }

    /// <summary>MVP 结算：隐藏主窗暂停背景动画，模态播放内嵌《梦的翅膀》MV；播放期间暂停背景音乐，关闭后恢复。</summary>
    private void OnPlayMvpVideo(object sender, RoutedEventArgs e)
    {
        bool wasPlaying = MusicService.IsPlaying;
        if (wasPlaying)
        {
            try { MusicService.TogglePlayPause(); } catch { /* ignore */ }
        }
        SoundEngine.Play(SoundEngine.Kind.Click, _flexMode);
        Hide();
        try
        {
            var win = new MvpVideoWindow();
            win.ShowDialog();
        }
        catch (Exception ex)
        {
            try { AppendLog("MVP 结算播放失败：" + ex.Message); } catch { /* ignore */ }
        }
        finally
        {
            try
            {
                Show();
                Activate();
                if (WindowState == WindowState.Minimized) WindowState = WindowState.Maximized;
                PositionMvpButton();
            }
            catch { /* ignore */ }
            if (wasPlaying && MusicService.IsPaused)
            {
                try { MusicService.TogglePlayPause(); } catch { /* ignore */ }
            }
            AppendLog("MVP 结算：已播放《梦的翅膀》");
        }
    }

    private void SyncSynthState()
    {
        bool playing = MusicService.IsPlaying;
        bool paused = MusicService.IsPaused;
        SynthViz.IsPlaying = playing;
        BtnSynthPlay.Content = playing ? "❚❚ 暂停" : "▶ 播放";
        BtnBgm.IsChecked = playing;
        BtnBgm.Content = playing ? "♫ 暂停音乐" : "♫ 播放音乐";
        string state = _muted ? "MUTED" : (playing ? "PLAYING" : (paused ? "PAUSED" : "待机"));
        SynthStateText.Text = state;
        var stateBrush = (Brush)(_muted
            ? FindResource("Rose")
            : (playing ? FindResource("Mint") : (paused ? FindResource("Amber") : FindResource("TextMute"))));
        SynthStateText.Foreground = stateBrush;
        SynthStateDot.Fill = stateBrush;
        SynthLed.Fill = playing && !_muted ? (Brush)FindResource("Mint") : (Brush)FindResource("TextMute");
    }

    // ============ 股票行情 ============
    private void InitStocks() => UpdateStocks();

    private void OnRefreshStocks(object sender, RoutedEventArgs e)
    {
        _stocks.Tick();
        UpdateStocks();
        SoundEngine.Play(SoundEngine.Kind.Click, _flexMode);
    }

    private void OnToggleStockAuto(object sender, RoutedEventArgs e)
    {
        AppendLog(StockAutoRefresh.IsChecked == true ? "行情自动刷新已开启" : "行情自动刷新已暂停");
    }

    private int _selectedStockIndex;

    private void SelectStock(int index)
    {
        if (index < 0 || index >= _stocks.Quotes.Count) return;
        if (_selectedStockIndex == index) return;
        _selectedStockIndex = index;
        SoundEngine.Play(SoundEngine.Kind.Click, _flexMode);
        UpdateStocks();
    }

    private void UpdateStocks()
    {
        StockIndexValue.Text = _stocks.Index.ToString("F2");
        StockIndexChange.Text = $"{_stocks.IndexChange:+#0.00;-#0.00;0.00}%";
        StockIndexChange.Foreground = _stocks.IndexChange >= 0
            ? (Brush)FindResource("Rose") : (Brush)FindResource("Mint");
        StockTime.Text = "更新 " + DateTime.Now.ToString("HH:mm:ss");

        // 指数日 K 线
        var idxCandles = _stocks.IndexCandles;
        IndexCandleChart.Candles = idxCandles.ToArray();
        if (idxCandles.Count > 0)
        {
            var last = idxCandles[^1];
            double chg = last.Open > 0 ? (last.Close - last.Open) / last.Open * 100 : 0;
            IndexCandleInfo.Text = $"收 {last.Close:F2}   涨跌 {(chg >= 0 ? "+" : "")}{chg:F2}%   {last.Time:MM-dd}";
        }

        RenderStockList();
        UpdateSelectedStockPanel();
    }

    private void RenderStockList()
    {
        StockList.Children.Clear();
        double[] widths = { 92, 86, 82, 82, 122, 1 };
        var header = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var w in widths)
            header.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = w == 1 ? new GridLength(1, GridUnitType.Star) : new GridLength(w)
            });
        string[] cols = { "代码", "名称", "现价", "涨跌幅", "最高 / 最低", "走势" };
        for (int c = 0; c < cols.Length; c++)
        {
            var t = new TextBlock { Text = cols[c], Style = (Style)FindResource("Caption") };
            Grid.SetColumn(t, c);
            header.Children.Add(t);
        }
        StockList.Children.Add(header);

        for (int qi = 0; qi < _stocks.Quotes.Count; qi++)
        {
            var q = _stocks.Quotes[qi];
            bool selected = qi == _selectedStockIndex;
            var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            foreach (var w in widths)
                row.ColumnDefinitions.Add(new ColumnDefinition
                {
                    Width = w == 1 ? new GridLength(1, GridUnitType.Star) : new GridLength(w)
                });

            var marker = new Border
            {
                Width = 3, CornerRadius = new CornerRadius(2),
                Background = selected ? (Brush)FindResource("Cyan") : Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 2, 0, 2)
            };
            Grid.SetColumn(marker, 0);
            row.Children.Add(marker);

            var up = q.ChangePercent >= 0;
            var color = up ? (Brush)FindResource("Rose") : (Brush)FindResource("Mint");
            var cells = new[]
            {
                new TextBlock { Text = q.Code, FontSize = 11.5, Foreground = (Brush)FindResource("TextDim"), FontFamily = new FontFamily("Cascadia Mono, Consolas") },
                new TextBlock { Text = q.Name, FontSize = 12.5, Foreground = selected ? (Brush)FindResource("Cyan") : Brushes.White, FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal },
                new TextBlock { Text = q.Price.ToString("F2"), FontSize = 12, Foreground = Brushes.White, FontFamily = new FontFamily("Cascadia Mono, Consolas") },
                new TextBlock { Text = $"{q.ChangePercent:+#0.00;-#0.00;0.00}%", FontSize = 12, Foreground = color, FontWeight = FontWeights.SemiBold },
                new TextBlock { Text = $"{q.High:F2} / {q.Low:F2}", FontSize = 11, Foreground = (Brush)FindResource("TextDim"), FontFamily = new FontFamily("Cascadia Mono, Consolas") },
                new TextBlock { Text = Spark(q.History), FontSize = 12.5, Foreground = color, FontFamily = new FontFamily("Cascadia Mono, Consolas") }
            };
            for (int c = 0; c < cells.Length; c++)
            {
                Grid.SetColumn(cells[c], c + 1);
                cells[c].VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(cells[c]);
            }

            var hit = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(6, 6, 6, 6),
                Cursor = Cursors.Hand,
                Background = selected
                    ? new SolidColorBrush(Color.FromArgb(0xFF, 0x12, 0x2B, 0x3A))
                    : Brushes.Transparent,
                BorderBrush = selected ? (Brush)FindResource("Cyan") : Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Child = row,
                Margin = new Thickness(0, 0, 0, 5)
            };
            int idx = qi;
            hit.MouseLeftButtonUp += (_, _) => SelectStock(idx);
            StockList.Children.Add(hit);
        }
    }

    private void UpdateSelectedStockPanel()
    {
        if (_stocks.Quotes.Count == 0) return;
        _selectedStockIndex = Math.Max(0, Math.Min(_stocks.Quotes.Count - 1, _selectedStockIndex));
        var q = _stocks.Quotes[_selectedStockIndex];
        SelStockTitle.Text = q.Name;
        SelStockCode.Text = q.Code;
        SelStockQuote.Text = $"{q.Price:F2}   {q.ChangePercent:+#0.00;-#0.00;0.00}%";
        SelStockQuote.Foreground = q.ChangePercent >= 0
            ? (Brush)FindResource("Rose") : (Brush)FindResource("Mint");

        var candles = q.Candles;
        StockCandleChart.Candles = candles.ToArray();
        if (candles.Count > 0)
        {
            var last = candles[^1];
            SelStockOHLC.Text = $"开 {last.Open:F2}  高 {last.High:F2}  低 {last.Low:F2}  收 {last.Close:F2}";
            SelMa5.Text = MaValue(candles, 5).ToString("F2");
            SelMa10.Text = MaValue(candles, 10).ToString("F2");
        }
    }

    private static double MaValue(IReadOnlyList<StockSimulator.Candle> candles, int period)
    {
        int n = Math.Min(period, candles.Count);
        if (n == 0) return 0;
        double sum = 0;
        for (int i = candles.Count - n; i < candles.Count; i++) sum += candles[i].Close;
        return sum / n;
    }

    private static string Spark(IReadOnlyList<double> data)
    {
        if (data.Count < 2) return "";
        double min = data.Min(), max = data.Max();
        char[] bars = { '▁', '▂', '▃', '▄', '▅', '▆', '▇', '█' };
        var sb = new System.Text.StringBuilder();
        for (int i = Math.Max(0, data.Count - 24); i < data.Count; i++)
        {
            double ratio = max > min ? (data[i] - min) / (max - min) : 0.5;
            sb.Append(bars[Math.Min(7, (int)(ratio * 7.99))]);
        }
        return sb.ToString();
    }

    // ============ 硬件信息 ============
    private void OnRefreshHardware(object sender, RoutedEventArgs e)
    {
        InitHardwareCards();
        SampleHardwareLive();
        GpuMonitor.RefreshAsync();
        SoundEngine.Play(SoundEngine.Kind.Click, _flexMode);
        AppendLog("已重新读取硬件信息与实时监控数据");
    }

    private void InitHardwareCards()
    {
        var h = HardwareInfo.Collect();
        var freqNote = h.CpuBaseMhz > 0 ? $" · 基础 {h.CpuBaseMhz} MHz" : "";
        var items = new (string Title, string Value, string Note)[]
        {
            ("处理器", h.CpuName, $"{h.CpuCores} 线程{freqNote}"),
            ("物理内存", $"{h.MemoryGB:F1} GB", "本地 RAM 容量"),
            ("显卡", h.GpuName, "主显示适配器"),
            ("操作系统", Environment.Is64BitOperatingSystem ? "Windows 64 位" : "Windows 32 位", $"{h.OsVersion} · {h.Architecture}"),
            ("网络适配器", h.NetworkAdapters, "活动连接"),
            ("主机 / 开机时长", h.MachineName, $"用户 {h.UserName} · 已开机 {h.Uptime} · {h.DriveCount} 个就绪盘符")
        };
        HardwareCards.Children.Clear();
        foreach (var it in items)
        {
            var card = new Border
            {
                Style = (Style)FindResource("CardBorder"),
                Padding = new Thickness(14, 9, 14, 9),
                Margin = new Thickness(5)
            };
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = it.Title, Style = (Style)FindResource("Label") });
            sp.Children.Add(new TextBlock
            {
                Text = it.Value,
                FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Cyan"),
                TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 4, 0, 4)
            });
            sp.Children.Add(new TextBlock
            {
                Text = it.Note, Style = (Style)FindResource("Caption"),
                TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis
            });
            card.Child = sp;
            HardwareCards.Children.Add(card);
        }
    }

    private const double LiveBarMax = 420;

    private void SampleHardwareLive()
    {
        var s = _metrics.Collect();

        LiveCpuVal.Text = s.CpuCurrentMhz > 0
            ? $"{s.CpuCurrentMhz:F0} MHz · {s.Cpu:F1}%"
            : $"{s.Cpu:F1}%";
        LiveCpuBar.Width = Math.Max(2, s.Cpu / 100.0 * LiveBarMax);

        LiveMemVal.Text = $"{s.MemoryUsedGB:F1} / {s.MemoryTotalGB:F1} GB ({s.MemoryUsedPercent:F0}%)";
        LiveMemBar.Width = Math.Max(2, s.MemoryUsedPercent / 100.0 * LiveBarMax);

        // GPU：后台刷新 + 读取缓存，UI 线程永不阻塞
        GpuMonitor.RefreshAsync();
        var g = GpuMonitor.Current;
        if (g.Available)
        {
            LiveGpuVal.Text = $"{g.Util:F0}% · {g.MemUsedMB:F0}/{g.MemTotalMB:F0} MB · {g.TempC:F0}°C";
            LiveGpuBar.Width = Math.Max(2, g.Util / 100.0 * LiveBarMax);
            LiveGpuSub.Text = g.PowerW > 0
                ? $"实时功耗 {g.PowerW:F0} W · NVIDIA 显卡实时数据"
                : "NVIDIA 显卡实时数据";
        }
        else
        {
            LiveGpuVal.Text = "实时 GPU 数据不可用";
            LiveGpuBar.Width = 0;
            LiveGpuSub.Text = "未检测到 nvidia-smi（非 NVIDIA 显卡或驱动未提供该工具）";
        }

        double net = s.NetRecvKBps + s.NetSentKBps;
        LiveNetVal.Text = $"{s.NetRecvKBps:F0} / {s.NetSentKBps:F0} KB/s";
        LiveNetBar.Width = net > 0 ? Math.Max(2, Math.Min(LiveBarMax, net / 1024.0 * LiveBarMax)) : 0;
        LiveNetSub.Text = net > 1024 ? $"合计 {net / 1024.0:F2} MB/s · 当前进程 {s.ProcessCount} 个" : $"合计 {net:F0} KB/s · 当前进程 {s.ProcessCount} 个";

        if (s.HasBattery)
        {
            LiveBatVal.Text = $"{s.BatteryPercent}% · {(s.BatteryCharging ? "充电中" : "放电中")}";
            LiveBatBar.Width = Math.Max(2, s.BatteryPercent / 100.0 * LiveBarMax);
        }
        else
        {
            LiveBatVal.Text = "未检测到电池（台式机 / 已接通电源）";
            LiveBatBar.Width = 0;
        }

        RenderLiveDrives();

        var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
        LiveUpVal.Text = $"{up.Days} 天 {up.Hours:D2}:{up.Minutes:D2}:{up.Seconds:D2}";
        LiveProcVal.Text = $"本程序内存 {s.AppMemoryMB:F0} MB · 系统进程 {s.ProcessCount} 个";
        LiveStamp.Text = "采样 " + DateTime.Now.ToString("HH:mm:ss");
    }

    private void RenderLiveDrives()
    {
        LiveDrives.Children.Clear();
        IReadOnlyList<DriveEntry> drives;
        try { drives = DriveInfoService.GetDrives(); }
        catch { return; }

        foreach (var d in drives)
        {
            var row = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            var head = new DockPanel();
            head.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(d.Label) ? d.Name : $"{d.Name}  {d.Label}",
                FontSize = 11.5,
                Foreground = (Brush)FindResource("Text"),
                FontFamily = new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI")
            });
            var info = new TextBlock
            {
                Text = $"可用 {DriveInfoService.FormatBytes(d.FreeBytes)} / 共 {DriveInfoService.FormatBytes(d.TotalBytes)}",
                FontSize = 10.5,
                Foreground = (Brush)FindResource("TextDim"),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            DockPanel.SetDock(info, Dock.Right);
            head.Children.Add(info);
            row.Children.Add(head);

            var track = new Border
            {
                Height = 7,
                Margin = new Thickness(0, 5, 0, 0),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(Color.FromArgb(0xFF, 0x1C, 0x30, 0x42))
            };
            double ratio = Math.Max(0, Math.Min(1, d.UsedRatio));
            track.Child = new Border
            {
                Width = Math.Max(3, ratio * 390),
                HorizontalAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(4),
                Background = new LinearGradientBrush(
                    Color.FromArgb(0xFF, 0x22, 0xD3, 0xEE),
                    Color.FromArgb(0xFF, 0x34, 0xD3, 0x99),
                    new Point(0, 0), new Point(1, 0))
            };
            row.Children.Add(track);
            LiveDrives.Children.Add(row);
        }
    }

    // ============ 性能监控 ============
    private void SamplePerformance()
    {
        var s = _metrics.Collect();
        PerfCpuVal.Text = $"{s.Cpu:F1}%";
        PerfMemVal.Text = $"{s.MemoryUsedPercent:F0}%";
        PerfNetVal.Text = $"{s.NetRecvKBps:F0} / {s.NetSentKBps:F0} KB/s";
        PerfExtra.Text = $"进程 {s.ProcessCount} · 本程序 {s.AppMemoryMB:F0} MB · 内存 {s.MemoryUsedGB:F1}/{s.MemoryTotalGB:F1} GB";
        PerfCpuBar.Width = Math.Max(2, s.Cpu / 100.0 * 340);
        PerfMemBar.Width = Math.Max(2, s.MemoryUsedPercent / 100.0 * 340);
        Push(_cpuHistory, s.Cpu);
        Push(_memHistory, s.MemoryUsedPercent);
        Push(_netHistory, s.NetRecvKBps + s.NetSentKBps);
        CpuChart.Samples = _cpuHistory.ToArray();
        MemChart.Samples = _memHistory.ToArray();
        NetChart.Samples = _netHistory.ToArray();
    }

    private static void Push(List<double> list, double value)
    {
        list.Add(value);
        if (list.Count > 60) list.RemoveAt(0);
    }

    // ============ 快捷工具启动器 ============
    private void InitTools()
    {
        ToolGrid.Children.Clear();
        foreach (var tool in ToolLauncher.Tools)
        {
            var card = new Border
            {
                Style = (Style)FindResource("CardBorder"),
                Width = 224, Height = 104,
                Margin = new Thickness(7),
                Padding = new Thickness(14, 12, 14, 12),
                Cursor = Cursors.Hand
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var badge = new Border
            {
                Width = 42, Height = 42, CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.FromArgb(0xFF, 0x12, 0x2B, 0x38)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0xFF, 0x22, 0xD3, 0xEE)),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center
            };
            badge.Child = new TextBlock
            {
                Text = tool.Glyph, FontSize = tool.Glyph.Length > 2 ? 10 : 13,
                FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Cyan"),
                FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(badge, 0);
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            info.Children.Add(new TextBlock { Text = tool.Name, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
            info.Children.Add(new TextBlock { Text = tool.Description, Style = (Style)FindResource("Caption"), Margin = new Thickness(0, 4, 0, 0) });
            info.Children.Add(new TextBlock { Text = tool.Category, Style = (Style)FindResource("Caption"), Foreground = (Brush)FindResource("Mint"), Margin = new Thickness(0, 3, 0, 0) });
            Grid.SetColumn(info, 1);
            g.Children.Add(badge);
            g.Children.Add(info);
            card.Child = g;
            card.MouseLeftButtonUp += (_, _) =>
            {
                var (ok, msg) = ToolLauncher.Launch(tool);
                SoundEngine.Play(ok ? SoundEngine.Kind.Launch : SoundEngine.Kind.Click, _flexMode);
                AppendLog(msg);
                card.BorderBrush = ok ? (Brush)FindResource("Mint") : (Brush)FindResource("Rose");
            };
            ToolGrid.Children.Add(card);
        }
    }
}
