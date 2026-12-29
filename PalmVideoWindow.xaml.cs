using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using JiaohaoOS.Services;

namespace JiaohaoOS;

/// <summary>
/// 掌纹登录界面（独立过渡页，位于原版开机页之前）：
/// 锁定待机态只显示静态待机帧（手掌已就绪 + 等待掌纹验证，零视频解码）；
/// 用户按下/触摸屏幕任意区域（或 Space/Enter）后才开始掌纹识别：从手掌就绪时刻起播离线成片
/// （扫描掌纹 → 交叉比对 → 验证通过），期间忽略任何输入、不可跳过；验证通过后定格片刻并自动通知 App 交叉淡入原版开机页。
/// 视频不可用时走兜底验证计时（不直接跳过，也不卡死）。
/// </summary>
public partial class PalmVideoWindow : Window
{
    /// <summary>验证通过（自动触发，App 据此交叉淡入原版开机页）。</summary>
    public event Action? Verified;

    private enum Stage { Idle, Preparing, Scanning, Verified, Closed }

    private readonly DispatcherTimer _openTimeout = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(5.0) };
    private readonly DispatcherTimer _scanWatchdog = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(5.5) };
    private readonly DispatcherTimer _verifyHold = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly DispatcherTimer _fallbackVerify = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(2200) };

    private Stage _stage = Stage.Idle;
    private string? _path;
    private bool _prepared, _raised, _closed;

    public PalmVideoWindow()
    {
        InitializeComponent();
        _openTimeout.Tick += (_, _) => BeginFallbackVerify();
        _scanWatchdog.Tick += (_, _) => OnScanComplete();
        _fallbackVerify.Tick += (_, _) => OnScanComplete();
        _verifyHold.Tick += (_, _) => CompleteVerification();
    }

    /// <summary>后台把内嵌 MP4 流式解压到版本缓存（只落盘文件，不打开媒体管线、不占用解码内存）。</summary>
    public async Task PrepareAsync()
    {
        if (_prepared || _closed) return;
        _prepared = true;
        try { _path = await PalmVideoService.EnsureVideoAsync(); } catch { _path = null; }
    }

    private void OnPointerDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        StartScan();
    }

    private void OnTouchDown(object sender, TouchEventArgs e)
    {
        e.Handled = true;
        StartScan();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter or Key.Return or Key.Escape)
        {
            e.Handled = true;
            StartScan();
        }
    }

    /// <summary>按下后开始掌纹识别与验证（仅待机态响应；识别/验证进行中忽略输入，不跳过流程）。</summary>
    private async void StartScan()
    {
        if (_closed || _stage != Stage.Idle) return;
        _stage = Stage.Preparing;
        // 识别开始后收起待机粒子层，后续粒子/扫描特效由成片承载，降低合成开销
        try { IdleFxLayer.Visibility = Visibility.Collapsed; } catch { /* ignore */ }
        if (string.IsNullOrEmpty(_path)) await PrepareAsync();
        if (_closed) return;
        if (string.IsNullOrEmpty(_path)) { BeginFallbackVerify(); return; }
        try
        {
            Player.Source = new Uri(_path, UriKind.Absolute);
            Player.Play(); // LoadedBehavior=Manual：赋值 Source 后需 Play 才会真正打开媒体管线
            _openTimeout.Start();
        }
        catch { BeginFallbackVerify(); }
    }

    private void OnMediaOpened(object? sender, RoutedEventArgs e)
    {
        if (_closed || _stage != Stage.Preparing) return;
        _openTimeout.Stop();
        try
        {
            Player.IsMuted = true;
            Player.Volume = 0;
        }
        catch { /* ignore */ }
        try
        {
            // 从待机帧同一时刻起播（手掌已显现、扫描即将开始），既无缝衔接又省去 0.95s 入场
            Player.Position = TimeSpan.FromSeconds(PalmVideoService.PlaybackStartSeconds);
            Player.Play();
        }
        catch { BeginFallbackVerify(); return; }
        _stage = Stage.Scanning;
        _scanWatchdog.Stop();
        _scanWatchdog.Start();
        try
        {
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160));
            fade.Completed += (_, _) =>
            {
                try { if (!_closed) IdleImage.Visibility = Visibility.Collapsed; } catch { /* ignore */ }
            };
            Player.BeginAnimation(OpacityProperty, fade);
        }
        catch
        {
            try { Player.Opacity = 1; IdleImage.Visibility = Visibility.Collapsed; } catch { /* ignore */ }
        }
    }

    /// <summary>成片异常/缺失：保留待机画面，按兜底计时完成验证（不跳过识别流程）。</summary>
    private void BeginFallbackVerify()
    {
        if (_closed || _raised || _stage is Stage.Idle or Stage.Verified or Stage.Closed) return;
        _openTimeout.Stop();
        _scanWatchdog.Stop();
        try { Player.Stop(); } catch { /* ignore */ }
        try { Player.Close(); } catch { /* ignore */ }
        try { Player.Visibility = Visibility.Collapsed; } catch { /* ignore */ }
        try { IdleImage.Visibility = Visibility.Visible; } catch { /* ignore */ }
        _stage = Stage.Scanning;
        _fallbackVerify.Stop();
        _fallbackVerify.Start();
    }

    private void OnMediaEnded(object? sender, RoutedEventArgs e) => OnScanComplete();

    private void OnMediaFailed(object? sender, ExceptionRoutedEventArgs e) => BeginFallbackVerify();

    /// <summary>识别成片播完（已验证画面已显示）→ 定格短暂停留后自动解锁。</summary>
    private void OnScanComplete()
    {
        if (_closed || _raised) return;
        if (_stage == Stage.Idle) return;
        if (_stage == Stage.Preparing) { BeginFallbackVerify(); return; }
        if (_stage == Stage.Verified) return;
        bool fallback = _fallbackVerify.IsEnabled;
        _scanWatchdog.Stop();
        _fallbackVerify.Stop();
        _openTimeout.Stop();
        _stage = Stage.Verified;
        try { Player.Pause(); } catch { /* ignore */ }
        _verifyHold.Stop();
        _verifyHold.Interval = TimeSpan.FromMilliseconds(fallback ? 120 : 520);
        _verifyHold.Start();
    }

    private void CompleteVerification()
    {
        if (_closed || _raised) return;
        _raised = true;
        _verifyHold.Stop();
        _scanWatchdog.Stop();
        _fallbackVerify.Stop();
        _openTimeout.Stop();
        _stage = Stage.Verified;
        try { Player.Pause(); } catch { /* ignore */ } // 停止解码，保留已验证末帧作为交叉淡入遮罩
        try { Verified?.Invoke(); } catch { /* App 侧已兜底 */ }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _closed = true;
        _stage = Stage.Closed;
        _openTimeout.Stop();
        _scanWatchdog.Stop();
        _verifyHold.Stop();
        _fallbackVerify.Stop();
        try { Player.Stop(); } catch { /* ignore */ }
        try { Player.Close(); } catch { /* ignore */ }
        try { Player.Source = null; } catch { /* ignore */ }
    }
}
