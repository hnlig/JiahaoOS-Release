using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace JiaohaoOS.Controls;

/// <summary>
/// 轻量背景特效层：代码雨 + 霓虹粒子（漂移、连线、鼠标斥力）。
/// 单一 DrawingVisual 绘制、低优先级 DispatcherTimer 驱动、所有字形与画笔预缓存，
/// 每帧零分配；输入、扫描与状态计时永远优先。
/// </summary>
public sealed class CodeRainCanvas : FrameworkElement
{
    private sealed class Column
    {
        public double Head;
        public double Speed;
        public int Length;
        public int Phase;
    }

    private sealed class Particle
    {
        public double X, Y, Vx, Vy;
        public double Radius;
        public int Shade;
    }

    private static readonly string[] Tokens =
    {
        "01", "10", "{}", "[]", "=>", "::", "0x", "FS", "DIR", "I/O",
        "NTFS", "SCAN", "0F", "FF", "//", "<>", "++", "&&", "|", "#",
        "A7", "3E", "C:", "EOF"
    };

    private const int Buckets = 8;
    private static readonly Typeface FontFace = new Typeface(
        new FontFamily("Cascadia Mono, Consolas"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private readonly List<Column> _columns = new();
    private readonly List<Particle> _particles = new();
    // 逐 token/亮度档位预渲染的字形精灵（设备 DPI 位图）：每帧仅 DrawImage，避免数百次文本布局与 GlyphRun 分配
    private readonly BitmapSource?[,] _sprites = new BitmapSource?[Tokens.Length, Buckets];
    private readonly double[,] _spriteW = new double[Tokens.Length, Buckets];
    private readonly double[,] _spriteH = new double[Tokens.Length, Buckets];
    private readonly Brush[] _particleBrushes = new Brush[Buckets];
    private readonly Pen[] _linkPens = new Pen[4];
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromMilliseconds(33)
    };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Random _rng = new(20261222);
    private double _lastFrameMs;
    private double _lastFpsReportMs;
    private int _frameCount;
    private double _rowHeight = 22;
    private double _colWidth = 30;
    private double _dpi = 1.0;
    private int _density = 2;
    private bool _flexMode;
    private Point _mouse = new(-9999, -9999);
    private Window? _window;
    private double _baseIntervalMs;
    private double _renderEmaMs;
    private int _framesSinceAdapt;
    private bool _slowPacing;

    public event Action<int>? FpsUpdated;

    public int Density
    {
        get => _density;
        set
        {
            if (_density == value) return;
            _density = Math.Max(0, Math.Min(3, value));
            RebuildAll();
            UpdateTimer();
            InvalidateVisual();
        }
    }

    /// <summary>装逼模式：粒子密度翻倍、代码雨提升一档、辉光增强。</summary>
    public bool FlexMode
    {
        get => _flexMode;
        set
        {
            if (_flexMode == value) return;
            _flexMode = value;
            RebuildAll();
            UpdateTimer();
            InvalidateVisual();
        }
    }

    public void SetMouse(Point p) => _mouse = p;
    public void ResetMouse() => _mouse = new Point(-9999, -9999);

    public CodeRainCanvas()
    {
        IsHitTestVisible = false;
        // 低配模式：帧间隔放宽至约 20 FPS（效果不变，CPU 更低）；实际渲染过慢时还会自动再让帧
        bool low = Environment.GetEnvironmentVariable("JIAHAO_LOW_SPEC") == "1";
        _baseIntervalMs = low ? 50 : 33;
        _timer.Interval = TimeSpan.FromMilliseconds(_baseIntervalMs);
        BuildBrushes();
        _timer.Tick += OnTick;
        IsVisibleChanged += (_, _) => { _lastFrameMs = _clock.Elapsed.TotalMilliseconds; UpdateTimer(); };
        Loaded += (_, _) =>
        {
            _window = Window.GetWindow(this);
            if (_window is not null) _window.StateChanged += OnWindowStateChanged;
            _lastFrameMs = _clock.Elapsed.TotalMilliseconds;
            UpdateTimer();
        };
        Unloaded += (_, _) =>
        {
            if (_window is not null) _window.StateChanged -= OnWindowStateChanged;
            _window = null;
            _timer.Stop();
        };
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        _lastFrameMs = _clock.Elapsed.TotalMilliseconds;
        UpdateTimer();
    }

    private void UpdateTimer()
    {
        bool minimized = _window?.WindowState == WindowState.Minimized;
        if (IsLoaded && IsVisible && !minimized && _density > 0) _timer.Start();
        else _timer.Stop();
    }

    private void BuildBrushes()
    {
        for (int b = 0; b < Buckets; b++)
        {
            // 前景浮层：粒子透明度收敛，浮于 UI 之上仍保证文字可读
            byte alpha = (byte)(30 + b * 18);
            var color = b >= 6
                ? Color.FromArgb(alpha, 0x67, 0xE8, 0xF9)
                : (b >= 3 ? Color.FromArgb(alpha, 0x22, 0xD3, 0xEE)
                          : Color.FromArgb(alpha, 0x34, 0xD3, 0x99));
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            _particleBrushes[b] = brush;
        }
        for (int i = 0; i < _linkPens.Length; i++)
        {
            var pen = new Pen(_particleBrushes[Math.Min(Buckets - 1, 2 + i)], i == 0 ? 0.6 : 0.8);
            pen.Freeze();
            _linkPens[i] = pen;
        }
    }

    private void BuildTexts(double dpi)
    {
        _dpi = dpi;
        for (int b = 0; b < Buckets; b++)
        {
            // 前景代码雨：头部不高于 45%，叠加面板文字依旧清晰
            byte alpha = (byte)(14 + b * 15);
            Color color = b <= 3
                ? Color.FromArgb(alpha, 0x34, 0xD3, 0x99)
                : (b == 7 ? Color.FromArgb(alpha, 0x67, 0xE8, 0xF9)
                          : Color.FromArgb(alpha, 0x22, 0xD3, 0xEE));
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            for (int i = 0; i < Tokens.Length; i++)
            {
                var ft = new FormattedText(
                    Tokens[i], CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    FontFace, 12.0, brush, dpi);
                int pw = Math.Max(1, (int)Math.Ceiling(ft.Width * dpi));
                int ph = Math.Max(1, (int)Math.Ceiling(ft.Height * dpi));
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                    dc.DrawText(ft, new Point(0, 0));
                var rtb = new RenderTargetBitmap(pw, ph, 96.0 * dpi, 96.0 * dpi, PixelFormats.Pbgra32);
                rtb.Render(dv);
                rtb.Freeze();
                _sprites[i, b] = rtb;
                _spriteW[i, b] = pw / dpi;
                _spriteH[i, b] = ph / dpi;
            }
        }
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        // 首次按实际 DPI 构建字形缓存（避免构造时先按 1.0 构建再在高 DPI 下重建一次）
        if (_sprites[0, 0] is null || Math.Abs(dpi - _dpi) > 0.01) BuildTexts(dpi);
        RebuildAll();
        InvalidateVisual();
    }

    private void RebuildAll()
    {
        _columns.Clear();
        _particles.Clear();
        if (ActualWidth < 10 || ActualHeight < 10) return;

        int effectiveDensity = _density <= 0 ? 0 : (_flexMode ? Math.Min(3, _density + 1) : _density);
        if (effectiveDensity > 0)
        {
            int count = (int)Math.Ceiling(ActualWidth / _colWidth);
            double ratio = effectiveDensity switch { 1 => 0.40, 2 => 0.72, _ => (_flexMode ? 0.80 : 0.92) };
            int active = Math.Max(1, (int)(count * ratio));
            int rows = Math.Max(4, (int)Math.Ceiling(ActualHeight / _rowHeight));
            for (int i = 0; i < active; i++)
            {
                _columns.Add(new Column
                {
                    Head = _rng.Next(0, rows + 12),
                    Speed = 3.5 + _rng.NextDouble() * 5.5,
                    Length = _flexMode ? 3 + _rng.Next(5) : 4 + _rng.Next(5),
                    Phase = _rng.Next(Tokens.Length)
                });
            }
        }

        // 粒子数量按面积自适应，装逼模式约 1.6 倍（上限 58，保证 O(n²) 连线开销可控）；密度「关」时完全停绘
        int pCount = effectiveDensity <= 0 ? 0 : (int)Math.Min(_flexMode ? 58 : 40, ActualWidth * ActualHeight / 42000.0);
        if (pCount > 0) pCount = Math.Max(12, pCount);
        for (int i = 0; i < pCount; i++)
        {
            _particles.Add(new Particle
            {
                X = _rng.NextDouble() * ActualWidth,
                Y = _rng.NextDouble() * ActualHeight,
                Vx = (_rng.NextDouble() - 0.5) * 34,
                Vy = (_rng.NextDouble() - 0.5) * 34,
                Radius = 1.2 + _rng.NextDouble() * 1.8,
                Shade = _rng.Next(2, Buckets)
            });
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (!IsVisible || _density <= 0 || ActualWidth < 10) return;
        if (_window?.WindowState == WindowState.Minimized) return;

        double now = _clock.Elapsed.TotalMilliseconds;
        double dt = Math.Min(0.12, (now - _lastFrameMs) / 1000.0);
        if (dt < 0.020) return; // 30 FPS 上限
        _lastFrameMs = now;

        double rows = Math.Max(4, ActualHeight / _rowHeight);
        foreach (var c in _columns)
        {
            c.Head += c.Speed * dt;
            if (c.Head - c.Length > rows)
            {
                c.Head = -_rng.Next(1, 8);
                c.Speed = 3.5 + _rng.NextDouble() * 5.5;
                c.Length = 4 + _rng.Next(5);
            }
        }

        double w = ActualWidth, h = ActualHeight;
        foreach (var p in _particles)
        {
            p.X += p.Vx * dt;
            p.Y += p.Vy * dt;
            if (p.X < 0 || p.X > w) p.Vx = -p.Vx;
            if (p.Y < 0 || p.Y > h) p.Vy = -p.Vy;
            p.X = Math.Max(0, Math.Min(w, p.X));
            p.Y = Math.Max(0, Math.Min(h, p.Y));

            // 鼠标斥力
            double dx = p.X - _mouse.X, dy = p.Y - _mouse.Y;
            double d2 = dx * dx + dy * dy;
            if (d2 < 11000 && d2 > 1)
            {
                double d = Math.Sqrt(d2);
                p.X += dx / d * (110 - d) * 0.18;
                p.Y += dy / d * (110 - d) * 0.18;
            }
        }

        InvalidateVisual();

        _frameCount++;
        if (now - _lastFpsReportMs >= 600)
        {
            int fps = (int)Math.Round(_frameCount * 1000.0 / Math.Max(1, now - _lastFpsReportMs));
            FpsUpdated?.Invoke(fps);
            _frameCount = 0;
            _lastFpsReportMs = now;
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth < 10 || _density <= 0 || _sprites[0, 0] is null) return;
        long renderStart = Stopwatch.GetTimestamp();

        // 1) 霓虹粒子连线
        double linkDistSq = _flexMode ? 14500 : 12000;
        for (int i = 0; i < _particles.Count; i++)
        {
            var a = _particles[i];
            for (int j = i + 1; j < _particles.Count; j++)
            {
                var b = _particles[j];
                double dx = a.X - b.X, dy = a.Y - b.Y;
                double d2 = dx * dx + dy * dy;
                if (d2 < linkDistSq)
                {
                    int penIdx = Math.Min(_linkPens.Length - 1,
                        (int)((1 - d2 / linkDistSq) * _linkPens.Length));
                    dc.DrawLine(_linkPens[penIdx], new Point(a.X, a.Y), new Point(b.X, b.Y));
                }
            }
        }

        // 2) 粒子本体
        foreach (var p in _particles)
        {
            double r = p.Radius * (_flexMode ? 1.35 : 1.0);
            dc.DrawEllipse(_particleBrushes[p.Shade], null, new Point(p.X, p.Y), r, r);
        }

        // 3) 代码雨
        if (_columns.Count == 0) { TrackRenderCost(renderStart); return; }
        double rows = Math.Ceiling(ActualHeight / _rowHeight);
        for (int ci = 0; ci < _columns.Count; ci++)
        {
            var c = _columns[ci];
            double x = ci * _colWidth + _colWidth * 0.5;
            int headRow = (int)c.Head;
            for (int k = 0; k < c.Length; k++)
            {
                int row = headRow - k;
                if (row < 0 || row > rows) continue;
                int bucket = (Buckets - 1) - (int)((double)k / c.Length * Buckets);
                if (bucket < 0) bucket = 0;
                int ti = (c.Phase + row * 3 + k) % Tokens.Length;
                var spr = _sprites[ti, bucket];
                if (spr is null) continue;
                // 预渲染精灵居中绘制：与原先 TextAlignment.Center 的排版位置一致
                dc.DrawImage(spr, new Rect(x - _spriteW[ti, bucket] * 0.5, row * _rowHeight, _spriteW[ti, bucket], _spriteH[ti, bucket]));
            }
        }
        TrackRenderCost(renderStart);
    }

    /// <summary>自适应用帧预算：绘制过重时自动降帧率（视觉效果/速度不变），恢复宽裕后再回到基准帧率。</summary>
    private void TrackRenderCost(long startTimestamp)
    {
        double ms = (Stopwatch.GetTimestamp() - startTimestamp) * 1000.0 / Stopwatch.Frequency;
        _renderEmaMs = _renderEmaMs <= 0 ? ms : _renderEmaMs * 0.88 + ms * 0.12;
        if (++_framesSinceAdapt < 24) return;
        _framesSinceAdapt = 0;
        double cur = _timer.Interval.TotalMilliseconds;
        double maxInterval = _baseIntervalMs >= 50 ? 66 : 50; // 低配极端场景可再让到约 15 FPS，避免拖慢输入
        if (_renderEmaMs > 13.0 && cur < maxInterval)
        {
            _slowPacing = true;
            _timer.Interval = TimeSpan.FromMilliseconds(maxInterval);
            _lastFrameMs = _clock.Elapsed.TotalMilliseconds;
        }
        else if (_slowPacing && _renderEmaMs < 7.0 && cur > _baseIntervalMs)
        {
            _slowPacing = false;
            _timer.Interval = TimeSpan.FromMilliseconds(_baseIntervalMs);
            _lastFrameMs = _clock.Elapsed.TotalMilliseconds;
        }
    }
}
