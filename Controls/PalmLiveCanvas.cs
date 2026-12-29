using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace JiaohaoOS.Controls;

/// <summary>
/// 代码版掌纹解锁实时动画（纯 WPF 实时绘制，不加载 palm.mp4 / palm_idle.png）。
/// 直接复用与视频版成片相同的 PalmRenderer（同一套绘制代码与时间轴）：
/// 待机锁定时以 idle 模式渲染待机帧（等待掌纹验证）→ 按下/触摸后从 0.95s 起实时渲染 5.00s 扫描→交叉比对→验证通过流程
/// → 定格已验证画面约 0.52s 后触发 Verified，画面与视频版逐帧一致（按 16:9 居中留边等比缩放）。
/// </summary>
public sealed class PalmLiveCanvas : FrameworkElement
{
    public event Action? Verified;

    private const double PlaybackStart = 0.95;
    private const double PlaybackEnd = 5.00;
    private const double HoldSeconds = 0.52;

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private IntroVideo.PalmRenderer? _idleRenderer;
    private IntroVideo.PalmRenderer? _scanRenderer;
    private int _state; // 0 idle, 1 scanning, 2 verified-hold, 3 done
    private double _scanStart, _verifiedAt;
    private bool _running, _raised;

    public PalmLiveCanvas()
    {
        ClipToBounds = true;
        _timer.Tick += OnTick;
    }

    public void Begin()
    {
        if (_running) return;
        _running = true; _state = 0; _raised = false;
        _idleRenderer ??= new IntroVideo.PalmRenderer(1920, 1080, idle: true);
        _clock.Restart();
        _timer.Start();
        InvalidateVisual();
    }

    public void Stop() { _running = false; _timer.Stop(); }

    public void Trigger()
    {
        if (!_running || _state != 0) return;
        _state = 1;
        _scanStart = _clock.Elapsed.TotalSeconds;
        _scanRenderer ??= new IntroVideo.PalmRenderer(1920, 1080);
        InvalidateVisual();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (!_running) return;
        double now = _clock.Elapsed.TotalSeconds;
        if (_state == 1)
        {
            double elapsed = now - _scanStart;
            if (elapsed >= PlaybackEnd - PlaybackStart)
            {
                _state = 2;
                _verifiedAt = now;
            }
        }
        else if (_state == 2 && !_raised && now - _verifiedAt >= HoldSeconds)
        {
            _raised = true; _state = 3;
            try { Verified?.Invoke(); } catch { /* App 侧兜底 */ }
            return;
        }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth, h = ActualHeight;
        if (w < 4 || h < 4) return;
        dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, w, h));
        if (!_running) return;
        double scale = Math.Min(w / 1920.0, h / 1080.0);
        double ox = (w - 1920.0 * scale) / 2.0, oy = (h - 1080.0 * scale) / 2.0;
        double t;
        IntroVideo.PalmRenderer? renderer;
        if (_state == 0)
        {
            renderer = _idleRenderer;
            t = 0; // idle 模式内部固定渲染 0.95s 待机帧
        }
        else
        {
            double elapsed = Math.Max(0, _clock.Elapsed.TotalSeconds - _scanStart);
            renderer = _scanRenderer;
            if (_state == 1) t = Math.Min(PlaybackEnd, PlaybackStart + elapsed);
            else t = PlaybackEnd; // 验证通过定格末帧
        }
        if (renderer is null) return;
        dc.PushTransform(new TranslateTransform(ox, oy));
        dc.PushTransform(new ScaleTransform(scale, scale));
        renderer.DrawFrame(dc, t);
        dc.Pop();
        dc.Pop();
    }
}
