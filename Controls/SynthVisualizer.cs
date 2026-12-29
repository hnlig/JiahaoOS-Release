using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace JiaohaoOS.Controls;

/// <summary>
/// 合成器频谱 + 波形可视化：22 根发光频谱柱与一条示波曲线。
/// 低优先级定时器（约 25 FPS），仅面板可见且激活时运行；全部画笔预缓存，零分配绘制。
/// 频谱为合成动画：随音量、播放状态与 LOW/MID/HI 推子实时变化。
/// </summary>
public sealed class SynthVisualizer : FrameworkElement
{
    private const int Bars = 22;

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromMilliseconds(
            Environment.GetEnvironmentVariable("JIAHAO_LOW_SPEC") == "1" ? 50 : 40)
    };
    private Window? _window;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly double[] _phase = new double[Bars];
    private readonly double[] _speed = new double[Bars];
    private readonly Brush _barBrush;
    private readonly Pen _wavePen;
    private readonly Pen _gridPen;
    private readonly Pen _peakPen;
    private double _time;
    private bool _active;

    public double Level { get; set; } = 0.55;
    public bool IsPlaying { get; set; }
    public double Bass { get; set; } = 0.65;
    public double Mid { get; set; } = 0.65;
    public double Treble { get; set; } = 0.65;

    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value) return;
            _active = value;
            _clock.Restart();
            UpdateTimer();
        }
    }

    private void UpdateTimer()
    {
        bool minimized = _window?.WindowState == WindowState.Minimized;
        if (_active && IsVisible && !minimized) _timer.Start(); else _timer.Stop();
    }

    private void OnWindowStateChanged(object? sender, EventArgs e) => UpdateTimer();

    public SynthVisualizer()
    {
        IsHitTestVisible = false;
        var rng = new Random(20261222);
        for (int i = 0; i < Bars; i++)
        {
            _phase[i] = rng.NextDouble() * Math.PI * 2;
            _speed[i] = 2.4 + rng.NextDouble() * 4.2;
        }

        var bar = new LinearGradientBrush
        {
            StartPoint = new Point(0, 1),
            EndPoint = new Point(0, 0),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0xF0, 0x22, 0xD3, 0xEE), 0),
                new GradientStop(Color.FromArgb(0xF0, 0x8B, 0x5C, 0xF6), 0.55),
                new GradientStop(Color.FromArgb(0xF0, 0xFB, 0x71, 0x85), 1)
            }
        };
        bar.Freeze();
        _barBrush = bar;

        var wave = new Pen(new SolidColorBrush(Color.FromArgb(0xE0, 0x67, 0xE8, 0xF9)), 1.4)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        wave.Freeze();
        _wavePen = wave;

        var grid = new Pen(new SolidColorBrush(Color.FromArgb(0x38, 0x1B, 0x2E, 0x40)), 1);
        grid.Freeze();
        _gridPen = grid;

        var peak = new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0xFF, 0xFF, 0xFF)), 1);
        peak.Freeze();
        _peakPen = peak;

        _timer.Tick += OnTick;
        IsVisibleChanged += (_, _) => UpdateTimer();
        Loaded += (_, _) =>
        {
            _window = Window.GetWindow(this);
            if (_window is not null) _window.StateChanged += OnWindowStateChanged;
            UpdateTimer();
        };
        Unloaded += (_, _) =>
        {
            _timer.Stop();
            if (_window is not null) _window.StateChanged -= OnWindowStateChanged;
            _window = null;
        };
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (!IsVisible || _window?.WindowState == WindowState.Minimized) return;
        _time += 0.04;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth, h = ActualHeight;
        if (w < 40 || h < 24) return;

        const double top = 4, bottom = 2;
        double plotH = h - top - bottom;

        // 网格基线
        for (int i = 1; i <= 2; i++)
        {
            double y = top + plotH * i / 3.0;
            dc.DrawLine(_gridPen, new Point(0, y), new Point(w, y));
        }

        double energy = IsPlaying ? 0.24 + 0.76 * Math.Max(0, Math.Min(1, Level)) : 0.15;
        double slot = w / Bars;
        double barW = Math.Max(2.0, slot * 0.58);

        for (int i = 0; i < Bars; i++)
        {
            double band = i < 8 ? Bass : (i < 15 ? Mid : Treble);
            double shape = 1.0 - Math.Abs(i - (Bars - 1) / 2.0) / (Bars / 2.0) * 0.72;
            double osc = 0.5 + 0.5 * Math.Sin(_time * _speed[i] + _phase[i]);
            double osc2 = 0.5 + 0.5 * Math.Sin(_time * (_speed[i] * 0.53) + _phase[i] * 1.7);
            double amp = (0.28 + 0.72 * osc) * (0.45 + 0.55 * osc2);
            double shapeGain = 0.42 + 0.58 * band;
            double bh = Math.Max(2.0, Math.Min(plotH, amp * shapeGain * shape * energy * plotH * 1.55));

            double x = i * slot + (slot - barW) / 2;
            dc.DrawRoundedRectangle(_barBrush, null, new Rect(x, top + plotH - bh, barW, bh), 1.5, 1.5);

            if (bh > plotH * 0.55)
                dc.DrawLine(_peakPen, new Point(x, top + plotH - bh - 1.5), new Point(x + barW, top + plotH - bh - 1.5));
        }

        // 示波曲线
        const int points = 72;
        double mid = top + plotH * 0.5;
        double bandAvg = (Bass + Mid + Treble) / 3.0;
        double ampWave = (IsPlaying ? 0.25 + 0.75 * Level : 0.12) * (0.35 + 0.65 * bandAvg) * plotH * 0.30;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            for (int i = 0; i < points; i++)
            {
                double nx = (double)i / (points - 1);
                double x = nx * w;
                double env = Math.Sin(Math.PI * nx);
                double y = mid - env * ampWave * (
                    Math.Sin(_time * 3.1 + nx * 17.0) * 0.62 +
                    Math.Sin(_time * 5.3 + nx * 31.0) * 0.30 +
                    Math.Sin(_time * 1.7 + nx * 7.0) * 0.28);
                if (i == 0) ctx.BeginFigure(new Point(x, y), false, false);
                else ctx.LineTo(new Point(x, y), true, false);
            }
        }
        geo.Freeze();
        dc.DrawGeometry(null, _wavePen, geo);
    }
}
