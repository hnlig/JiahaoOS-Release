using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace JiaohaoOS.Controls;

/// <summary>
/// Jiahao OS 手机开机风格启动界面（与霓虹代码 Logo 动画刻意区分，2.45s，可跳过）：
/// 深蓝极光渐变底 + 流动极光光带 + 冰蓝星尘雪粒（46 颗，浮沉闪烁/景深）+ 环绕 Logo 的星芒光点（16 颗）+
/// 玻璃反光扫掠 + 收尾冰晶火花（与霓虹代码/glitch 风格的第二段明确区分）。
/// 纯白精确双笔 Logo 静态淡入；「Jiahao OS」白色标题以光带擦写显现并呼吸；
/// 白色/冰蓝细线性进度条 0→100%；底部大字「天冷加衣,寂寞加哥」清晰可读。
/// 全部自绘、零子元素、零第三方库；低配自适应减半粒子密度、逐帧零新建画笔。
/// </summary>
public sealed class BootCanvas : FrameworkElement
{
    public const double TotalSeconds = 2.45;
    public event Action? Finished;

    /// <summary>是否被用户点击 / 空格 / Esc 跳过。</summary>
    public bool Skipped { get; private set; }

    private const double TitleBegin = 0.12, TitleDur = 0.66;
    private const double BarBegin = 0.20, BarEnd = 2.02;
    private const double QuoteBegin = 0.55, QuoteDur = 0.62;
    private const double RippleAt = 2.06;
    private const string QuoteText = "天冷加衣,寂寞加哥";

    private static readonly Typeface DisplayFace = new(
        new FontFamily("Segoe UI Semibold, Microsoft YaHei UI, Segoe UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface QuoteFace = new(
        new FontFamily("Microsoft YaHei UI, Segoe UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface MonoFace = new(
        new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private sealed class DustFx
    {
        public double X, Y, R, Phase, Speed, Depth, Vx, Vy;
        public int Bucket;
    }

    private sealed class GlintFx
    {
        public double Angle, Radius, Omega, Phase, Size;
        public int Bucket;
    }

    private sealed class SparkFx
    {
        public double Angle, Dist, Life, Size;
        public int Bucket;
    }

    private sealed class FlakeFx
    {
        public double X, Y, R, Phase, Speed, Spin, Drift, Vy;
    }

    private readonly Random _rng = new(20261226);
    private readonly Stopwatch _clock = new();
    private readonly List<(FormattedText Ft, double X)> _quoteChars = new();
    private readonly List<DustFx> _dustFx = new();
    private readonly List<FlakeFx> _flakes = new();
    private readonly List<GlintFx> _glints = new();
    private readonly List<SparkFx> _endSparks = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
    private double _lastTickMs;
    private double _minFrameMs = 28.0;

    private bool _running, _finished, _sceneReady;
    private double _offlineTime = double.NaN, _offlineDpi;
    private double _dpi = 1.0, _sceneW, _sceneH;
    private double W, H, minDim, lw, cx, cyLogo, titleFont, titleTop, titleW, barW, barY, quoteY, quoteFont;

    private Geometry _logoGeo = null!, _titleGeo = null!;
    private Pen _logoCorePen = null!, _logoGlowSoftPen = null!, _logoGlowWidePen = null!;
    private Pen _titleGlowSoftPen = null!, _titleGlowWidePen = null!;
    private Pen _barTrackPen = null!, _barFillGlowPen = null!;
    private Brush _logoFill = null!, _titleFill = null!, _barFillBrush = null!, _barShimmer = null!;
    private Brush _barHeadHalo = null!;
    private Brush _bgGradient = null!, _auroraBlue = null!, _auroraTeal = null!, _auroraIndigo = null!;
    private Brush _wipeEdge = null!, _rippleBrush = null!;
    private Brush _floorBrush = null!;
    private Pen _barPen = null!, _quoteLinePen = null!, _ripplePen = null!;
    private readonly Brush[] _fxBrushes = new Brush[4];
    private readonly Pen[] _fxGlintPens = new Pen[3];
    private Brush _dustGlow = null!, _sweepBandBrush = null!, _auroraRibbon = null!;
    private Pen _fxCrystalPen = null!, _barHeadRingPen = null!, _ripplePen2 = null!;
    private Brush _logoHalo = null!, _horizonGlow = null!, _curtainBrush = null!, _quoteGlow = null!, _sparkHalo = null!, _wipeEdgeHalo = null!;
    private Brush _titleSheenBrush = null!, _bootLabelBrush = null!, _shootingStarBrush = null!;
    private Pen _logoHotPen = null!, _logoTracePen = null!, _logoTraceGlowPen = null!, _bootArcPen = null!, _bootArcGlowPen = null!;
    private Pen _barTickPen = null!, _bracketPen = null!, _titleUnderlinePen = null!, _shootingStarPen = null!, _shootingStarGlowPen = null!;
    private Pen _bootRayGlowPen = null!, _bootRayThinPen = null!;
    private Geometry? _bootRaysGeo, _bootArcGeo1, _bootArcGeo2;
    private Point _bootArcEnd1, _bootArcEnd2;
    private FormattedText _bootTopLabel = null!, _bootBottomLeft = null!, _bootBottomRight = null!;
    private Point[] _traceW = Array.Empty<Point>(), _traceLam = Array.Empty<Point>();
    private double[] _traceWCum = Array.Empty<double>(), _traceLamCum = Array.Empty<double>();
    private double _bootLabelY;
    private double _quality = 1.0;

    public BootCanvas()
    {
        IsHitTestVisible = true;
        ClipToBounds = true;
        _timer.Tick += OnFrame;
        Loaded += (_, _) => { if (!_running && !_finished) InvalidateVisual(); };
        Unloaded += (_, _) => Stop();
    }

    /// <summary>启动时间轴：低优先级 30 FPS 上限（低配机自动让帧，视觉时间轴不变）。</summary>
    public void Begin()
    {
        if (_running || _finished) return;
        _running = true;
        _lastTickMs = 0;
        bool low = Environment.GetEnvironmentVariable("JIAHAO_LOW_SPEC") == "1";
        _timer.Interval = TimeSpan.FromMilliseconds(low ? 41 : 33);
        _minFrameMs = low ? 37.0 : 28.0;
        _quality = low ? 0.62 : 1.0;
        _clock.Restart();
        _timer.Start();
        InvalidateVisual();
    }

    private void Stop()
    {
        _running = false;
        _timer.Stop();
    }

    public void Skip()
    {
        if (!_running || _finished) return;
        if (Environment.GetEnvironmentVariable("JIAHAO_NO_SKIP") == "1") return;
        Skipped = true;
        Finish();
    }

    private void Finish()
    {
        if (_finished) return;
        _finished = true;
        Stop();
        Dispatcher.BeginInvoke(new Action(() => Finished?.Invoke()));
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        if (!_running || _finished) return;
        double ms = _clock.Elapsed.TotalMilliseconds;
        if (ms >= TotalSeconds * 1000.0) { Finish(); return; }
        // 核显/低配自适应：帧间隔 >58 ms 时粒子密度减半，并把帧间隔放宽到 ≥22 FPS，避免阻塞启动与转场
        if (_lastTickMs > 0 && ms - _lastTickMs > 58.0)
        {
            if (_quality > 0.62) _quality = 0.62;
            if (_timer.Interval.TotalMilliseconds < 45) _timer.Interval = TimeSpan.FromMilliseconds(45);
        }
        if (ms - _lastTickMs < _minFrameMs) return;
        _lastTickMs = ms;
        InvalidateVisual();
    }

    /// <summary>离线逐帧录制入口（tools/App --render-boot）：以指定时间与 DPI 同步渲染一帧到 DrawingContext。</summary>
    public void RenderOfflineFrame(DrawingContext dc, double time, double dpi)
    {
        _offlineTime = time;
        _offlineDpi = dpi;
        OnRender(dc);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        _sceneReady = false;
        InvalidateVisual();
    }

    // =====================================================================
    //  场景构建
    // =====================================================================
    private void EnsureScene()
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 60 || h < 60) return;
        if (_sceneReady && Math.Abs(w - _sceneW) < 0.5 && Math.Abs(h - _sceneH) < 0.5) return;
        _sceneW = w; _sceneH = h;
        _dpi = _offlineDpi > 0 ? _offlineDpi : VisualTreeHelper.GetDpi(this).PixelsPerDip;
        W = w; H = h;
        minDim = Math.Min(w, h);

        lw = Math.Clamp(minDim * 0.118, 86, 144);
        cx = w * 0.5;
        cyLogo = h * 0.345;
        titleFont = Math.Clamp(minDim * 0.050, 38, 64);
        titleTop = cyLogo + lw * LogoMark.Aspect * 0.5 + lw * 0.34;
        barW = Math.Clamp(minDim * 0.32, 260, 440);
        barY = titleTop + titleFont * 1.52 + minDim * 0.030;
        quoteFont = Math.Clamp(minDim * 0.024, 20, 34);
        quoteY = h - Math.Clamp(minDim * 0.095, 84, 118);
        _bootLabelY = Math.Clamp(h * 0.036, 22, 42);

        BuildVisuals();
        _sceneReady = true;
    }

    private void BuildVisuals()
    {
        // 深蓝极光背景（与黑底霓虹代码动画明确区分）
        var bg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x08, 0x13, 0x22), 0));
        bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x04, 0x0B, 0x16), 0.55));
        bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x01, 0x04, 0x08), 1));
        _bgGradient = Freeze(bg);

        _auroraBlue = MakeRadial(Color.FromArgb(0x4C, 0x2F, 0x7A, 0xC4), Color.FromArgb(0x1A, 0x1D, 0x4F, 0x8A), Color.FromArgb(0x00, 0x08, 0x13, 0x22));
        _auroraTeal = MakeRadial(Color.FromArgb(0x3A, 0x2A, 0x92, 0x9E), Color.FromArgb(0x14, 0x17, 0x5B, 0x66), Color.FromArgb(0x00, 0x04, 0x0B, 0x16));
        _auroraIndigo = MakeRadial(Color.FromArgb(0x38, 0x4B, 0x5C, 0xD8), Color.FromArgb(0x12, 0x24, 0x2E, 0x88), Color.FromArgb(0x00, 0x01, 0x04, 0x08));

        // Logo（纯白珠光 + 冷白微辉光：白→冰蓝白→纯白 渐变核心 + 细亮芯，不再使用青/紫/粉霓虹）
        _logoGeo = LogoMark.BuildGeometry(cx, cyLogo, lw);
        double sw = Math.Max(5.5, lw * 0.066);
        var coreGrad = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(cx - lw * 0.55, cyLogo - lw * LogoMark.Aspect * 0.55),
            EndPoint = new Point(cx + lw * 0.55, cyLogo + lw * LogoMark.Aspect * 0.55)
        };
        coreGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xFF, 0xFF), 0.0));
        coreGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0xE9, 0xF6, 0xFF), 0.34));
        coreGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0xC2, 0xE8, 0xFF), 0.57));
        coreGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0xF6, 0xFC, 0xFF), 0.8));
        coreGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xFF, 0xFF), 1.0));
        coreGrad.Freeze();
        _logoCorePen = Freeze(new Pen(coreGrad, sw)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        _logoHotPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xF0, 0xFF, 0xFF, 0xFF)), sw * 0.30)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        _logoGlowSoftPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x52, 0xBF, 0xE3, 0xFF)), sw * 1.5)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        _logoGlowWidePen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x24, 0x9F, 0xD8, 0xFF)), sw * 2.5)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        _logoFill = Freeze(new SolidColorBrush(Color.FromRgb(0xF4, 0xF8, 0xFD)));

        // 标题 "Jiahao OS"（白色→冰蓝，光带擦写）
        var titleFt = new FormattedText("Jiahao OS", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            DisplayFace, titleFont, Brushes.White, _dpi);
        titleW = titleFt.Width;
        _titleGeo = titleFt.BuildGeometry(new Point(cx - titleW / 2, titleTop));
        _titleGeo.Freeze();
        _titleGlowSoftPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x38, 0xBF, 0xE3, 0xFF)), Math.Max(3, titleFont * 0.09)));
        _titleGlowWidePen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x1E, 0x8F, 0xC9, 0xFF)), Math.Max(5, titleFont * 0.20)));
        var titleFill = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(cx - titleW / 2, titleTop),
            EndPoint = new Point(cx + titleW / 2, titleTop + titleFont)
        };
        titleFill.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xFF, 0xFF), 0));
        titleFill.GradientStops.Add(new GradientStop(Color.FromRgb(0xEC, 0xF4, 0xFF), 0.55));
        titleFill.GradientStops.Add(new GradientStop(Color.FromRgb(0xBF, 0xDF, 0xFF), 1));
        _titleFill = Freeze(titleFill);

        // 擦写光边（竖向柔和亮带）
        var edge = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        edge.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0));
        edge.GradientStops.Add(new GradientStop(Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF), 0.55));
        edge.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xBF, 0xE3, 0xFF), 1));
        _wipeEdge = Freeze(edge);

        // 白色 / 冰蓝线性进度条
        var bar = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        bar.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xFF, 0xFF), 0));
        bar.GradientStops.Add(new GradientStop(Color.FromRgb(0xD6, 0xEC, 0xFF), 0.6));
        bar.GradientStops.Add(new GradientStop(Color.FromRgb(0x9F, 0xD8, 0xFF), 1));
        _barFillBrush = Freeze(bar);
        _barPen = Freeze(new Pen(_barFillBrush, 3.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        var floor = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        floor.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x01, 0x03, 0x06), 0));
        floor.GradientStops.Add(new GradientStop(Color.FromArgb(0xAA, 0x01, 0x03, 0x06), 1));
        _floorBrush = Freeze(floor);
        _quoteLinePen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0xBF, 0xE3, 0xFF)), 1.1));
        _barTrackPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xFF, 0x22, 0x36, 0x4B)), 3.6)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        _barFillGlowPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x3A, 0x9F, 0xD8, 0xFF)), 8.0)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        var shimmer = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        shimmer.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0));
        shimmer.GradientStops.Add(new GradientStop(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF), 0.5));
        shimmer.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1));
        _barShimmer = Freeze(shimmer);
        _barHeadHalo = MakeRadial(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x30, 0x9F, 0xD8, 0xFF), Color.FromArgb(0x00, 0x9F, 0xD8, 0xFF));

        // 结束涟漪
        _rippleBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x66, 0xCF, 0xE8, 0xFF)));
        _ripplePen = Freeze(new Pen(_rippleBrush, 1.4));

        // 底部小字（加大、加粗、加亮，逐字字距清晰可读）
        _quoteChars.Clear();
        double tracking = quoteFont * 0.28;
        double total = 0;
        var fts = new List<FormattedText>();
        var quoteBrush = new SolidColorBrush(Color.FromRgb(0xF2, 0xF9, 0xFF));
        foreach (var ch in QuoteText)
        {
            var ft = new FormattedText(ch.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                QuoteFace, quoteFont, quoteBrush, _dpi);
            fts.Add(ft);
            total += ft.WidthIncludingTrailingWhitespace + tracking;
        }
        total -= tracking;
        double qx = cx - total / 2;
        foreach (var ft in fts)
        {
            _quoteChars.Add((ft, qx));
            qx += ft.WidthIncludingTrailingWhitespace + tracking;
        }

        BuildFxResources();
    }

    /// <summary>冰蓝粒子 / 星芒 / 极光光带 / 玻璃反光缓存（一次构建，逐帧零新建画笔）。</summary>
    private void BuildFxResources()
    {
        Color[] cols =
        {
            Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), Color.FromArgb(0xFF, 0xCF, 0xE9, 0xFF),
            Color.FromArgb(0xFF, 0x67, 0xE8, 0xF9), Color.FromArgb(0xFF, 0x9F, 0xF0, 0xDC)
        };
        for (int i = 0; i < 4; i++)
        {
            var b = new SolidColorBrush(Color.FromArgb(i == 3 ? (byte)0xCC : (byte)0xE6, cols[i].R, cols[i].G, cols[i].B));
            b.Freeze();
            _fxBrushes[i] = b;
        }
        for (int i = 0; i < 3; i++)
        {
            var c = cols[i == 0 ? 1 : (i == 1 ? 2 : 0)];
            _fxGlintPens[i] = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xD8, c.R, c.G, c.B)), Math.Max(1.1, lw * 0.014))
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        }
        _dustGlow = MakeRadial(Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x55, 0x9F, 0xD8, 0xFF), Color.FromArgb(0x00, 0x67, 0xE8, 0xF9));

        var sweep = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        sweep.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0));
        sweep.GradientStops.Add(new GradientStop(Color.FromArgb(0x22, 0xCF, 0xE9, 0xFF), 0.35));
        sweep.GradientStops.Add(new GradientStop(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF), 0.55));
        sweep.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xCF, 0xE9, 0xFF), 1));
        _sweepBandBrush = Freeze(sweep);

        var ribbon = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        ribbon.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x5F, 0xB8, 0xDC), 0));
        ribbon.GradientStops.Add(new GradientStop(Color.FromArgb(0x1E, 0x9F, 0xD8, 0xFF), 0.5));
        ribbon.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x34, 0xD3, 0x99), 1));
        _auroraRibbon = Freeze(ribbon);

        // 星尘雪粒（46 颗，缓慢上浮 + 闪烁 + 前后景深）
        _dustFx.Clear();
        for (int i = 0; i < 46; i++)
        {
            double depth = _rng.NextDouble();
            _dustFx.Add(new DustFx
            {
                X = _rng.NextDouble() * W,
                Y = _rng.NextDouble() * H,
                R = 0.7 + depth * 1.9,
                Phase = _rng.NextDouble() * Math.PI * 2,
                Speed = 0.6 + _rng.NextDouble() * 1.6,
                Depth = depth,
                Vx = (_rng.NextDouble() - 0.5) * 16 * (0.4 + depth),
                Vy = -(5 + _rng.NextDouble() * 15) * (0.4 + depth),
                Bucket = i % 2 == 0 ? 1 : (i % 5 == 0 ? 3 : (i % 3 == 0 ? 2 : 0))
            });
        }

        // 环绕 Logo 的星芒光点（16 颗，椭圆轨道 + 前后景明暗 + 四角星芒）
        _glints.Clear();
        for (int i = 0; i < 16; i++)
        {
            double dir = _rng.NextDouble() < 0.5 ? -1 : 1;
            _glints.Add(new GlintFx
            {
                Angle = _rng.NextDouble() * Math.PI * 2,
                Radius = lw * (1.16 + _rng.NextDouble() * 0.62),
                Omega = dir * (0.30 + _rng.NextDouble() * 0.55),
                Phase = _rng.NextDouble() * Math.PI * 2,
                Size = 2.2 + _rng.NextDouble() * 3.6,
                Bucket = _rng.Next(4)
            });
        }

        // 收尾冰晶火花（2.06 s 涟漪时向外飘散）
        _endSparks.Clear();
        for (int i = 0; i < 20; i++)
        {
            _endSparks.Add(new SparkFx
            {
                Angle = _rng.NextDouble() * Math.PI * 2,
                Dist = lw * (0.55 + _rng.NextDouble() * 0.95),
                Life = 0.28 + _rng.NextDouble() * 0.22,
                Size = 1.6 + _rng.NextDouble() * 2.8,
                Bucket = _rng.Next(4)
            });
        }

        // ===== 精修层：冰晶笔触、标题擦写星芒、Logo 呼吸冷光、字句柔光、进度条头端脉冲 =====
        _fxCrystalPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xCC, 0xDF, 0xF4, 0xFF)), Math.Max(0.9, lw * 0.008))
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        _barHeadRingPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xAA, 0xCF, 0xE9, 0xFF)), 1.15)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        _ripplePen2 = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x3A, 0x9F, 0xD8, 0xFF)), 1.0)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        _logoHalo = MakeRadial(Color.FromArgb(0x50, 0xBF, 0xE3, 0xFF), Color.FromArgb(0x20, 0x2F, 0x7A, 0xC4), Color.FromArgb(0x00, 0x2F, 0x7A, 0xC4));
        _quoteGlow = MakeRadial(Color.FromArgb(0x34, 0x9F, 0xD8, 0xFF), Color.FromArgb(0x14, 0x67, 0xE8, 0xF9), Color.FromArgb(0x00, 0x67, 0xE8, 0xF9));
        _sparkHalo = MakeRadial(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x44, 0x9F, 0xD8, 0xFF), Color.FromArgb(0x00, 0x9F, 0xD8, 0xFF));
        _wipeEdgeHalo = MakeRadial(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x22, 0x9F, 0xD8, 0xFF), Color.FromArgb(0x00, 0x9F, 0xD8, 0xFF));

        // ===== 高级光影精修层：地平线冷光 / 极光幕帘 / 光轮 / 镜面高光 / 冰晶雪花 / 微标签 =====
        _horizonGlow = MakeRadial(Color.FromArgb(0x4E, 0xCF, 0xEC, 0xFF), Color.FromArgb(0x1E, 0x4F, 0x9F, 0xE8), Color.FromArgb(0x00, 0x2F, 0x7A, 0xC4));
        var curtain = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        curtain.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x5F, 0xB8, 0xDC), 0));
        curtain.GradientStops.Add(new GradientStop(Color.FromArgb(0x22, 0x9F, 0xD8, 0xFF), 0.42));
        curtain.GradientStops.Add(new GradientStop(Color.FromArgb(0x18, 0xCF, 0xEC, 0xFF), 0.62));
        curtain.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x4F, 0x9F, 0xE8), 1));
        _curtainBrush = Freeze(curtain);
        _titleSheenBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)));
        _bootLabelBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x9F, 0xC8, 0xE8)));
        _shootingStarBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xF0, 0xFF, 0xFF, 0xFF)));

        _logoTracePen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xD8, 0xF2, 0xFD, 0xFF)), Math.Max(3.5, lw * 0.068))
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        _logoTraceGlowPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x52, 0x9F, 0xE0, 0xFF)), Math.Max(9, lw * 0.16))
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        _bootArcPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x90, 0xBF, 0xE9, 0xFF)), 1.45)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        _bootArcGlowPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x26, 0x7F, 0xD4, 0xFF)), 5.5)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        _barTickPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x55, 0x9F, 0xD8, 0xFF)), 1.0));
        _bracketPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x70, 0x9F, 0xD8, 0xFF)), 1.15));
        _titleUnderlinePen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xA8, 0xCF, 0xE9, 0xFF)), 1.5));
        _shootingStarPen = Freeze(new Pen(_shootingStarBrush, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        _shootingStarGlowPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x3A, 0xBF, 0xE9, 0xFF)), 8.0)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        _bootRayGlowPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x0C, 0xCF, 0xEC, 0xFF)), Math.Max(10, lw * 0.13))
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        _bootRayThinPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x16, 0xDF, 0xF4, 0xFF)), 1.6)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });

        // 光轮射线（12 条冷白体积光束，极低透明度）
        _bootRaysGeo = BuildSpokeGeo(cx, cyLogo, lw * 0.72, lw * 3.9, 14, 0.12);
        // 环绕 Logo 的两道静态弧线（渲染时旋转 + 卫星）
        _bootArcGeo1 = BuildArcGeo(cx, cyLogo, lw * 1.52, lw * 1.12, -64, 118, out _bootArcEnd1);
        _bootArcGeo2 = BuildArcGeo(cx, cyLogo, lw * 1.86, lw * 1.38, 138, 84, out _bootArcEnd2);

        // 珠光高光轨迹点：大 W 四段连续 + 大 Λ 两段连续
        BuildTracePolyline(new[] { 0, 1, 2, 3 }, out _traceW, out _traceWCum);
        BuildTracePolyline(new[] { 4, 5 }, out _traceLam, out _traceLamCum);

        // 微标签（高冷英文疏排）
        _bootTopLabel = new FormattedText("J I A H A O   O S   ·   S E C U R E   B O O T", CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, MonoFace, 9.5, _bootLabelBrush, _dpi);
        _bootBottomLeft = new FormattedText("L O C A L   E N G I N E   ·   N O   N E T W O R K", CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, MonoFace, 8.8, _bootLabelBrush, _dpi);
        _bootBottomRight = new FormattedText("A U T O   B O O T   ·   P L E A S E   W A I T", CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, MonoFace, 8.8, _bootLabelBrush, _dpi);

        // 冰晶雪花（8 枚，缓慢自转上浮，低透明度）
        _flakes.Clear();
        for (int i = 0; i < 8; i++)
        {
            _flakes.Add(new FlakeFx
            {
                X = _rng.NextDouble() * W,
                Y = _rng.NextDouble() * H,
                R = lw * (0.034 + _rng.NextDouble() * 0.045),
                Phase = _rng.NextDouble() * Math.PI * 2,
                Speed = 0.7 + _rng.NextDouble() * 1.2,
                Spin = (_rng.NextDouble() - 0.5) * 0.9,
                Drift = (_rng.NextDouble() - 0.5) * 22,
                Vy = -(6 + _rng.NextDouble() * 12)
            });
        }
    }

    private static Geometry BuildSpokeGeo(double cx, double cy, double r0, double r1, int count, double phase)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            for (int i = 0; i < count; i++)
            {
                double a = i * Math.PI * 2 / count + phase;
                c.BeginFigure(new Point(cx + Math.Cos(a) * r0, cy + Math.Sin(a) * r0), false, false);
                c.LineTo(new Point(cx + Math.Cos(a) * r1, cy + Math.Sin(a) * r1), true, true);
            }
        }
        g.Freeze();
        return g;
    }

    private static Geometry BuildArcGeo(double cx, double cy, double rx, double ry, double startDeg, double sweepDeg, out Point end)
    {
        double a0 = startDeg * Math.PI / 180.0, a1 = (startDeg + sweepDeg) * Math.PI / 180.0;
        var p0 = new Point(cx + Math.Cos(a0) * rx, cy + Math.Sin(a0) * ry);
        var p1 = new Point(cx + Math.Cos(a1) * rx, cy + Math.Sin(a1) * ry);
        end = p1;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(p0, false, false);
            c.ArcTo(p1, new Size(rx, ry), 0, sweepDeg > 180, SweepDirection.Clockwise, true, true);
        }
        g.Freeze();
        return g;
    }

    private void BuildTracePolyline(int[] strokeIdx, out Point[] pts, out double[] cum)
    {
        var list = new List<Point>();
        foreach (int si in strokeIdx)
        {
            var p = LogoMark.MapStroke(LogoMark.Strokes[si], cx, cyLogo, lw);
            for (int j = 0; j < p.Length; j++)
            {
                if (list.Count > 0 && j == 0) continue;
                list.Add(p[j]);
            }
        }
        pts = list.ToArray();
        cum = new double[pts.Length];
        double acc = 0;
        cum[0] = 0;
        for (int i = 1; i < pts.Length; i++)
        {
            acc += (pts[i] - pts[i - 1]).Length;
            cum[i] = acc;
        }
    }

    // =====================================================================
    //  渲染
    // =====================================================================
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        EnsureScene();
        if (!_sceneReady) return;
        double t = !double.IsNaN(_offlineTime) ? _offlineTime : (_running || _finished ? _clock.Elapsed.TotalSeconds : 0);
        if (double.IsNaN(_offlineTime) && _finished) t = Math.Max(t, TotalSeconds);

        DrawBackdrop(dc, t);
        DrawAuroraCurtains(dc, t);
        DrawAuroraRibbons(dc, t);
        DrawGodRays(dc, t);
        DrawDustField(dc, t);
        DrawSnowCrystals(dc, t);
        DrawHorizonGlow(dc, t);
        DrawLogoOrbitArcs(dc, t);
        DrawLogoAura(dc, t);
        DrawShootingStars(dc, t);

        double inA = EaseOut(t / 0.42);

        // Logo：静态纯白珠光淡入 + 轻微收束缩放 + 高光沿笔画流动
        double logoA = EaseOut(t / 0.46);
        double pop = 1.055 - 0.055 * EaseOut(t / 0.62);
        if (t > 2.0) pop += 0.012 * Math.Sin(Math.PI * Clamp01((t - 2.0) / 0.36));
        dc.PushOpacity(logoA);
        dc.PushTransform(new ScaleTransform(pop, pop, cx, cyLogo));
        dc.DrawGeometry(null, _logoGlowWidePen, _logoGeo);
        dc.DrawGeometry(null, _logoGlowSoftPen, _logoGeo);
        dc.DrawGeometry(null, _logoCorePen, _logoGeo);
        dc.DrawGeometry(null, _logoHotPen, _logoGeo);
        DrawLogoTrace(dc, t);
        dc.Pop();
        dc.Pop();
        DrawLogoStars(dc, t, pop, logoA);

        DrawOrbitGlints(dc, t);
        DrawTitleWipe(dc, t, inA);
        DrawGlassSweep(dc, t);
        DrawProgressBar(dc, t, inA);
        DrawQuote(dc, t);
        DrawRipple(dc, t);
        DrawEndSparks(dc, t);
        DrawForegroundBokeh(dc, t);
        DrawBootFrame(dc, t);
    }

    // ===== 高级光影层绘制（全部使用构建期缓存资源，逐帧零新建画笔/画刷） =====
    private void DrawAuroraCurtains(DrawingContext dc, double t)
    {
        double a = EaseOut(t / 0.55);
        if (a <= 0.01) return;
        dc.PushOpacity(a * 0.86);
        dc.PushTransform(new RotateTransform(-9, cx, H * 0.5));
        double by = -H * 0.10, bh = H * 1.22;
        dc.PushTransform(new TranslateTransform(Math.Sin(t * 0.50) * W * 0.035, 0));
        dc.DrawRectangle(_curtainBrush, null, new Rect(cx - W * 0.36, by, W * 0.25, bh));
        dc.Pop();
        dc.PushTransform(new TranslateTransform(cx + W * 0.13 + Math.Cos(t * 0.42) * W * 0.030, 0));
        dc.DrawRectangle(_curtainBrush, null, new Rect(0, by + H * 0.04, W * 0.19, bh * 0.92));
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    private void DrawGodRays(DrawingContext dc, double t)
    {
        if (_bootRaysGeo is null) return;
        double a = EaseOut((t - 0.04) / 0.72);
        if (a <= 0.01) return;
        double pul = 0.52 + 0.28 * Math.Sin(t * 1.7 + 0.4);
        dc.PushOpacity(a * pul);
        dc.PushTransform(new RotateTransform(t * 3.4, cx, cyLogo));
        dc.DrawGeometry(null, _bootRayGlowPen, _bootRaysGeo);
        dc.DrawGeometry(null, _bootRayThinPen, _bootRaysGeo);
        dc.Pop();
        dc.Pop();
    }

    private void DrawSnowCrystals(DrawingContext dc, double t)
    {
        double a = EaseOut((t - 0.12) / 0.6);
        if (a <= 0.01) return;
        int step = _quality < 0.85 ? 2 : 1;
        for (int i = 0; i < _flakes.Count; i += step)
        {
            var f = _flakes[i];
            double x = (f.X + f.Drift * t) % W;
            if (x < 0) x += W;
            double y = (f.Y + f.Vy * t) % H;
            if (y < 0) y += H;
            double tw = 0.38 + 0.62 * (0.5 + 0.5 * Math.Sin(t * f.Speed * 1.6 + f.Phase));
            double alpha = a * tw * 0.40;
            double rot = f.Phase + t * f.Spin;
            dc.PushOpacity(alpha);
            dc.PushOpacity(0.55);
            dc.DrawEllipse(_dustGlow, null, new Point(x, y), f.R * 1.55, f.R * 1.55);
            dc.Pop();
            for (int k = 0; k < 3; k++)
            {
                double ang = rot + k * Math.PI / 3.0;
                double dx = Math.Cos(ang) * f.R, dy = Math.Sin(ang) * f.R;
                dc.DrawLine(_fxCrystalPen, new Point(x - dx, y - dy), new Point(x + dx, y + dy));
            }
            // 细枝冰晶
            for (int k = 0; k < 3; k++)
            {
                double ang = rot + k * Math.PI / 3.0 + Math.PI / 3.0;
                double bx = x + Math.Cos(ang - 1.05) * f.R, by = y + Math.Sin(ang - 1.05) * f.R;
                double tx = x + Math.Cos(ang - 0.55) * f.R * 0.42, ty = y + Math.Sin(ang - 0.55) * f.R * 0.42;
                dc.DrawLine(_fxCrystalPen, new Point(bx, by), new Point(tx, ty));
                bx = x + Math.Cos(ang + 1.05) * f.R; by = y + Math.Sin(ang + 1.05) * f.R;
                tx = x + Math.Cos(ang + 0.55) * f.R * 0.42; ty = y + Math.Sin(ang + 0.55) * f.R * 0.42;
                dc.DrawLine(_fxCrystalPen, new Point(bx, by), new Point(tx, ty));
            }
            dc.Pop();
        }
    }

    private void DrawHorizonGlow(DrawingContext dc, double t)
    {
        double a = EaseOut((t - 0.02) / 0.65);
        if (a <= 0.01) return;
        double pul = 0.66 + 0.34 * Math.Sin(t * 1.9 + 0.2);
        dc.PushOpacity(a * pul * 0.92);
        dc.DrawEllipse(_horizonGlow, null, new Point(cx, cyLogo + lw * 0.52), W * 0.26, lw * 0.64);
        dc.DrawEllipse(_horizonGlow, null, new Point(cx, cyLogo + lw * 0.50), W * 0.14, lw * 0.30);
        dc.Pop();
    }

    private void DrawLogoOrbitArcs(DrawingContext dc, double t)
    {
        if (_bootArcGeo1 is null || _bootArcGeo2 is null) return;
        double a = EaseOut((t - 0.22) / 0.62);
        if (a <= 0.01) return;
        dc.PushOpacity(a * 0.82);
        dc.PushTransform(new RotateTransform(t * 24.0, cx, cyLogo));
        dc.DrawGeometry(null, _bootArcGlowPen, _bootArcGeo1);
        dc.DrawGeometry(null, _bootArcPen, _bootArcGeo1);
        dc.DrawEllipse(_fxBrushes[0], null, _bootArcEnd1, 2.4, 2.4);
        dc.PushOpacity(0.55);
        dc.DrawEllipse(_dustGlow, null, _bootArcEnd1, 9, 9);
        dc.Pop();
        dc.Pop();

        dc.PushOpacity(a * 0.66);
        dc.PushTransform(new RotateTransform(-t * 17.0, cx, cyLogo));
        dc.DrawGeometry(null, _bootArcGlowPen, _bootArcGeo2);
        dc.DrawGeometry(null, _bootArcPen, _bootArcGeo2);
        dc.DrawEllipse(_fxBrushes[0], null, _bootArcEnd2, 1.9, 1.9);
        dc.PushOpacity(0.45);
        dc.DrawEllipse(_dustGlow, null, _bootArcEnd2, 7, 7);
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    private void DrawShootingStars(DrawingContext dc, double t)
    {
        // 两道克制的斜向流星划过（0.52–0.98s / 1.20–1.58s）
        DrawOneShootingStar(dc, t, 0.52, 0.46, W * 0.06, H * 0.17, W * 0.48, H * 0.10, W * 0.085, 0.78);
        DrawOneShootingStar(dc, t, 1.22, 0.38, W * 0.93, H * 0.23, -W * 0.34, H * 0.07, W * 0.065, 0.58);
    }

    private void DrawOneShootingStar(DrawingContext dc, double t, double start, double dur, double x0, double y0, double dx, double dy, double len, double peak)
    {
        double q = (t - start) / dur;
        if (q <= 0 || q >= 1) return;
        double e = EaseInOut(q);
        double hx = x0 + dx * e, hy = y0 + dy * e;
        double norm = Math.Sqrt(dx * dx + dy * dy);
        double tx = hx - dx / norm * len, ty = hy - dy / norm * len;
        double a = Math.Pow(Math.Sin(Math.PI * q), 0.8) * peak;
        dc.PushOpacity(a);
        dc.DrawLine(_shootingStarGlowPen, new Point(tx, ty), new Point(hx, hy));
        dc.DrawLine(_shootingStarPen, new Point(tx, ty), new Point(hx, hy));
        dc.PushOpacity(0.85);
        dc.DrawEllipse(_dustGlow, null, new Point(hx, hy), 13, 13);
        dc.Pop();
        dc.Pop();
    }

    private void DrawLogoTrace(DrawingContext dc, double t)
    {
        double q = (t - 0.52) / 0.64;
        if (q <= 0 || q >= 1) return;
        double a = Math.Pow(Math.Sin(Math.PI * Math.Min(1, q * 1.04)), 0.55);
        if (a <= 0.01) return;
        dc.PushOpacity(a * 0.95);
        DrawTraceOnPath(dc, _traceW, _traceWCum, EaseInOut(q));
        double qLam = Clamp01((q - 0.12) / 0.88);
        if (qLam > 0) DrawTraceOnPath(dc, _traceLam, _traceLamCum, EaseInOut(qLam));
        dc.Pop();
    }

    private void DrawTraceOnPath(DrawingContext dc, Point[] pts, double[] cum, double headP)
    {
        if (pts.Length < 2) return;
        double total = cum[^1];
        if (total <= 0) return;
        double head = total * headP;
        double from = Math.Max(0, head - total * 0.17);
        if (head - from < 1) return;
        var geo = BuildPolylinePartial(pts, cum, from, head);
        dc.PushOpacity(0.8);
        dc.DrawGeometry(null, _logoTraceGlowPen, geo);
        dc.Pop();
        dc.DrawGeometry(null, _logoTracePen, geo);
        // 笔尖光点
        for (int i = 1; i < pts.Length; i++)
        {
            if (head <= cum[i] + 0.01)
            {
                double seg = cum[i] - cum[i - 1];
                double r = seg > 0.01 ? Math.Max(0, Math.Min(1, (head - cum[i - 1]) / seg)) : 0;
                var hp = new Point(pts[i - 1].X + (pts[i].X - pts[i - 1].X) * r, pts[i - 1].Y + (pts[i].Y - pts[i - 1].Y) * r);
                dc.PushOpacity(0.75);
                dc.DrawEllipse(_dustGlow, null, hp, lw * 0.16, lw * 0.16);
                dc.Pop();
                dc.DrawEllipse(_fxBrushes[0], null, hp, 2.2, 2.2);
                break;
            }
        }
    }

    private static Geometry BuildPolylinePartial(Point[] pts, double[] cum, double fromDist, double toDist)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            bool started = false;
            double acc = 0;
            for (int j = 1; j < pts.Length; j++)
            {
                double seg = (pts[j] - pts[j - 1]).Length;
                double a = Math.Max(0, (fromDist - acc) / seg);
                double b = Math.Min(1, (toDist - acc) / seg);
                if (b > a)
                {
                    var p1 = new Point(pts[j - 1].X + (pts[j].X - pts[j - 1].X) * a, pts[j - 1].Y + (pts[j].Y - pts[j - 1].Y) * a);
                    var p2 = new Point(pts[j - 1].X + (pts[j].X - pts[j - 1].X) * b, pts[j - 1].Y + (pts[j].Y - pts[j - 1].Y) * b);
                    if (!started) { ctx.BeginFigure(p1, false, false); started = true; }
                    ctx.LineTo(p2, true, true);
                }
                acc += seg;
                if (acc >= toDist) break;
            }
        }
        geo.Freeze();
        return geo;
    }

    private void DrawLogoStars(DrawingContext dc, double t, double pop, double logoA)
    {
        if (logoA <= 0.02) return;
        (double nx, double ny, double phase, double size)[] tips =
        {
            (0.960, 0.036, 0.4, 1.15),
            (0.505, 0.036, 1.7, 0.95),
            (0.988, 0.950, 2.9, 0.85),
            (0.030, 0.047, 4.1, 0.88)
        };
        double boxW = lw * pop, boxH = lw * LogoMark.Aspect * pop;
        double left = cx - boxW * 0.5, top = cyLogo - boxH * 0.5;
        double appear = EaseOut((t - 0.42) / 0.5);
        double ripple = Pulse(t, RippleAt, 0.16);
        for (int i = 0; i < tips.Length; i++)
        {
            var tip = tips[i];
            double x = left + tip.nx * boxW, y = top + tip.ny * boxH;
            double tw = 0.38 + 0.62 * (0.5 + 0.5 * Math.Sin(t * 4.1 + tip.phase));
            double tw2 = 0.55 + 0.45 * Math.Sin(t * 2.3 + tip.phase * 0.8);
            double a = logoA * appear * tw * tw2 + ripple * 0.75 * logoA;
            if (a <= 0.02) continue;
            double s = lw * 0.050 * tip.size * (0.7 + 0.3 * tw) * (1 + 0.35 * ripple);
            dc.PushOpacity(Math.Min(1, a));
            dc.PushOpacity(0.55);
            dc.DrawEllipse(_dustGlow, null, new Point(x, y), s * 2.4, s * 2.4);
            dc.Pop();
            dc.DrawLine(_fxCrystalPen, new Point(x - s, y), new Point(x + s, y));
            dc.DrawLine(_fxCrystalPen, new Point(x, y - s), new Point(x, y + s));
            dc.PushOpacity(0.65);
            double sd = s * 0.42;
            dc.DrawLine(_fxCrystalPen, new Point(x - sd, y - sd), new Point(x + sd, y + sd));
            dc.DrawLine(_fxCrystalPen, new Point(x - sd, y + sd), new Point(x + sd, y - sd));
            dc.Pop();
            dc.DrawEllipse(_fxBrushes[0], null, new Point(x, y), s * 0.16, s * 0.16);
            dc.Pop();
        }
    }

    private void DrawBootFrame(DrawingContext dc, double t)
    {
        double a = EaseOut((t - 0.16) / 0.72);
        if (a <= 0.01) return;
        dc.PushOpacity(a * 0.76);
        dc.DrawText(_bootTopLabel, new Point(cx - _bootTopLabel.Width / 2, _bootLabelY));
        double ly = _bootLabelY + _bootTopLabel.Height * 0.52;
        double half = _bootTopLabel.Width * 0.5 + 12;
        dc.DrawLine(_bracketPen, new Point(cx - half - 24, ly), new Point(cx - half, ly));
        dc.DrawLine(_bracketPen, new Point(cx + half, ly), new Point(cx + half + 24, ly));
        dc.DrawEllipse(_fxBrushes[0], null, new Point(cx - half - 28, ly), 1.7, 1.7);
        dc.DrawEllipse(_fxBrushes[0], null, new Point(cx + half + 28, ly), 1.7, 1.7);
        dc.Pop();

        dc.PushOpacity(a * 0.82);
        double m = Math.Clamp(minDim * 0.045, 26, 46), l = Math.Clamp(minDim * 0.032, 18, 34);
        dc.DrawLine(_bracketPen, new Point(m, m + l), new Point(m, m)); dc.DrawLine(_bracketPen, new Point(m, m), new Point(m + l, m));
        dc.DrawLine(_bracketPen, new Point(W - m - l, m), new Point(W - m, m)); dc.DrawLine(_bracketPen, new Point(W - m, m), new Point(W - m, m + l));
        dc.DrawLine(_bracketPen, new Point(m, H - m - l), new Point(m, H - m)); dc.DrawLine(_bracketPen, new Point(m, H - m), new Point(m + l, H - m));
        dc.DrawLine(_bracketPen, new Point(W - m - l, H - m), new Point(W - m, H - m)); dc.DrawLine(_bracketPen, new Point(W - m, H - m), new Point(W - m, H - m - l));
        dc.Pop();

        dc.PushOpacity(a * 0.64);
        double bottomY = H - Math.Clamp(minDim * 0.042, 26, 46);
        dc.DrawText(_bootBottomLeft, new Point(m + 4, bottomY));
        dc.DrawText(_bootBottomRight, new Point(W - m - 4 - _bootBottomRight.Width, bottomY));
        dc.Pop();
    }

    private static double Pulse(double t, double center, double sigma)
    {
        double d = (t - center) / sigma;
        return Math.Exp(-d * d);
    }

    private void DrawLogoAura(DrawingContext dc, double t)
    {
        // Logo 背后冷白呼吸光晕（收束淡入，与玻璃扫光/涟漪呼应）
        double a = EaseOut(t / 0.62);
        if (a <= 0.01) return;
        double pul = 0.82 + 0.18 * Math.Sin(t * 1.6 + 0.4);
        double end = 1 - 0.45 * EaseInOut(Clamp01((t - 2.05) / 0.40));
        dc.PushOpacity(a * pul * 0.90 * end);
        dc.DrawEllipse(_logoHalo, null, new Point(cx, cyLogo), lw * 1.55, lw * 1.36);
        dc.Pop();
    }

    private void DrawAuroraRibbons(DrawingContext dc, double t)
    {
        // 三条缓慢漂移的宽幅极光光带（低成本矢量渐变矩形，带来流动氛围）
        double bw = W * 1.28;
        double bh = H * 0.30;
        dc.PushOpacity(0.90);
        dc.PushTransform(new TranslateTransform(Math.Sin(t * 0.55) * W * 0.06 - W * 0.12, H * 0.10 + Math.Cos(t * 0.42) * H * 0.03));
        dc.PushTransform(new RotateTransform(-11, W * 0.5, H * 0.28));
        dc.DrawRectangle(_auroraRibbon, null, new Rect(0, 0, bw, bh));
        dc.Pop(); dc.Pop();
        dc.PushTransform(new TranslateTransform(Math.Cos(t * 0.48 + 1.2) * W * 0.08 - W * 0.10, H * 0.52 + Math.Sin(t * 0.38) * H * 0.04));
        dc.PushTransform(new RotateTransform(9, W * 0.5, H * 0.52));
        dc.DrawRectangle(_auroraRibbon, null, new Rect(0, 0, bw, bh * 0.85));
        dc.Pop(); dc.Pop();
        dc.PushTransform(new TranslateTransform(Math.Sin(t * 0.36 + 2.1) * W * 0.07 - W * 0.14, H * 0.30 + Math.Cos(t * 0.50) * H * 0.05));
        dc.PushTransform(new RotateTransform(22, W * 0.5, H * 0.30));
        dc.DrawRectangle(_auroraRibbon, null, new Rect(0, 0, bw * 0.90, bh * 0.52));
        dc.Pop(); dc.Pop();
        dc.Pop();
    }

    private void DrawDustField(DrawingContext dc, double t)
    {
        double inA = EaseOut(t / 0.55);
        if (inA <= 0.01) return;
        int step = _quality < 0.85 ? 2 : 1;
        for (int i = 0; i < _dustFx.Count; i += step)
        {
            var p = _dustFx[i];
            double x = (p.X + p.Vx * t) % W;
            if (x < 0) x += W;
            double y = (p.Y + p.Vy * t) % H;
            if (y < 0) y += H;
            double tw = 0.42 + 0.58 * (0.5 + 0.5 * Math.Sin(t * (1.1 + p.Speed) + p.Phase));
            double alpha = inA * tw * (0.24 + 0.58 * p.Depth);
            dc.PushOpacity(alpha);
            dc.DrawEllipse(_fxBrushes[p.Bucket], null, new Point(x, y), p.R, p.R);
            if (p.R > 1.95)
            {
                dc.PushOpacity(0.36);
                dc.DrawEllipse(_dustGlow, null, new Point(x, y), p.R * 4.0, p.R * 4.0);
                dc.Pop();
            }
            // 近景亮尘升级为冰晶星芒（十字晶线 + 柔光，低配减半后仍保持克制）
            if (p.Depth > 0.55)
            {
                double g = p.R * 2.2 + 1.1 * Math.Sin(t * 2.0 + p.Phase);
                dc.PushOpacity(0.68);
                dc.DrawLine(_fxCrystalPen, new Point(x - g, y), new Point(x + g, y));
                dc.DrawLine(_fxCrystalPen, new Point(x, y - g), new Point(x, y + g));
                dc.Pop();
            }
            dc.Pop();
        }
    }

    private void DrawOrbitGlints(DrawingContext dc, double t)
    {
        double inA = EaseOut((t - 0.18) / 0.55);
        if (inA <= 0.01) return;
        int step = _quality < 0.85 ? 2 : 1;
        for (int i = 0; i < _glints.Count; i += step)
        {
            var g = _glints[i];
            double ang = g.Angle + g.Omega * t;
            double depth = Math.Sin(ang);
            double x = cx + Math.Cos(ang) * g.Radius;
            double y = cyLogo + depth * g.Radius * 0.72;
            double tw = 0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(t * 2.2 + g.Phase));
            double alpha = inA * tw * (0.36 + 0.64 * (0.5 + 0.5 * depth));
            double sz = g.Size * (0.72 + 0.38 * (0.5 + 0.5 * depth));
            var pen = _fxGlintPens[g.Bucket % 3];
            dc.PushOpacity(alpha * 0.92);
            if (depth > 0.10)
            {
                dc.PushOpacity(0.40);
                dc.DrawEllipse(_dustGlow, null, new Point(x, y), sz * 2.7, sz * 2.7);
                dc.Pop();
            }
            dc.DrawLine(pen, new Point(x - sz, y), new Point(x + sz, y));
            dc.DrawLine(pen, new Point(x, y - sz), new Point(x, y + sz));
            dc.DrawEllipse(_fxBrushes[g.Bucket], null, new Point(x, y), sz * 0.28, sz * 0.28);
            dc.Pop();
        }
    }

    private void DrawGlassSweep(DrawingContext dc, double t)
    {
        // 一次全屏斜向玻璃反光（0.60–1.15 s）：柔和光带掠过画面，无截断硬边
        double q = (t - 0.60) / 0.55;
        if (q <= 0 || q >= 1) return;
        double bandW = W * 0.22;
        double bx = -bandW - 120 + EaseInOut(q) * (W + bandW * 2 + 240);
        dc.PushOpacity(Math.Sin(Math.PI * q) * 0.62);
        dc.PushTransform(new TranslateTransform(bx, 0));
        dc.PushTransform(new SkewTransform(-16, 0, 0, 0));
        dc.DrawRectangle(_sweepBandBrush, null, new Rect(0, -40, bandW, H + 80));
        dc.Pop(); dc.Pop(); dc.Pop();
    }

    private void DrawEndSparks(DrawingContext dc, double t)
    {
        double q = (t - RippleAt) / 0.40;
        if (q <= 0 || q >= 1) return;
        int step = _quality < 0.85 ? 2 : 1;
        double e = EaseOut(q);
        for (int i = 0; i < _endSparks.Count; i += step)
        {
            var s = _endSparks[i];
            double r = lw * 0.55 + s.Dist * e;
            double x = cx + Math.Cos(s.Angle) * r;
            double y = cyLogo + Math.Sin(s.Angle) * r * 0.90;
            double alpha = (1 - q) * 0.90;
            double sz = s.Size * (1 - q * 0.45);
            var pen = _fxGlintPens[s.Bucket % 3];
            var sp = new Point(x, y);
            dc.PushOpacity(alpha);
            dc.PushOpacity(0.42);
            dc.DrawEllipse(_sparkHalo, null, sp, sz * 1.9, sz * 1.9);
            dc.Pop();
            dc.DrawLine(pen, new Point(x - sz, y), new Point(x + sz, y));
            dc.DrawLine(pen, new Point(x, y - sz), new Point(x, y + sz));
            dc.Pop();
        }
    }

    private void DrawForegroundBokeh(DrawingContext dc, double t)
    {
        // 少量前景柔焦光斑（增强景深，低透明度不与文字抢眼）
        int step = _quality < 0.85 ? 4 : 2;
        double inA = EaseOut(t / 0.6);
        if (inA <= 0.01) return;
        for (int i = 1; i < _dustFx.Count; i += step)
        {
            var p = _dustFx[i];
            if (p.Depth < 0.74) continue;
            double x = (p.X + p.Vx * t) % W; if (x < 0) x += W;
            double y = (p.Y + p.Vy * t) % H; if (y < 0) y += H;
            double tw = 0.5 + 0.5 * Math.Sin(t * 1.4 + p.Phase);
            dc.PushOpacity(inA * tw * 0.30);
            dc.DrawEllipse(_dustGlow, null, new Point(x, y), p.R * 6.5, p.R * 6.5);
            dc.Pop();
        }
    }

    private void DrawBackdrop(DrawingContext dc, double t)
    {
        dc.DrawRectangle(_bgGradient, null, new Rect(0, 0, W, H));

        // 三团缓慢漂移的极光光晕（替代粒子，营造手机开机高级深邃底）
        double r = minDim * 0.62;
        dc.DrawEllipse(_auroraBlue, null,
            new Point(cx + Math.Sin(t * 0.42) * minDim * 0.20, H * 0.36 + Math.Cos(t * 0.35) * minDim * 0.06), r, r * 0.88);
        dc.DrawEllipse(_auroraTeal, null,
            new Point(cx - minDim * 0.30 + Math.Cos(t * 0.30) * minDim * 0.10, H * 0.68 + Math.Sin(t * 0.38) * minDim * 0.05), r * 0.82, r * 0.72);
        dc.DrawEllipse(_auroraIndigo, null,
            new Point(cx + minDim * 0.32 + Math.Sin(t * 0.26 + 1.2) * minDim * 0.08, H * 0.22 + Math.Cos(t * 0.33) * minDim * 0.05), r * 0.74, r * 0.66);

        // 底部轻微暗角，突出底部文字可读
        dc.DrawRectangle(_floorBrush, null, new Rect(0, H * 0.72, W, H * 0.28));
    }

    private void DrawTitleWipe(DrawingContext dc, double t, double inA)
    {
        double p = EaseOut((t - TitleBegin) / TitleDur);
        if (p <= 0.004) return;
        double left = cx - titleW / 2 - titleFont * 0.4;
        double width = (titleW + titleFont * 0.8) * p;
        double top = titleTop - titleFont * 0.35;
        double height = titleFont * 1.9;

        double breathe = 0.72 + 0.28 * Math.Sin(t * 2.1 - 0.8);
        dc.PushOpacity(inA);
        dc.PushClip(new RectangleGeometry(new Rect(left, top, width, height)));
        dc.PushOpacity(0.55 + 0.45 * breathe);
        dc.DrawGeometry(null, _titleGlowWidePen, _titleGeo);
        dc.DrawGeometry(null, _titleGlowSoftPen, _titleGeo);
        dc.Pop();
        dc.DrawGeometry(_titleFill, null, _titleGeo);

        // 擦写光边 + 光边星芒
        if (p < 0.999)
        {
            double edgeX = left + width;
            double edgeA = 1 - p;
            dc.PushOpacity(edgeA * 0.9);
            dc.DrawRectangle(_wipeEdge, null, new Rect(edgeX - 18, top, 26, height));
            dc.Pop();
            dc.PushOpacity(edgeA * 0.95);
            dc.DrawEllipse(_wipeEdgeHalo, null, new Point(edgeX, top + height * 0.5), 30, height * 0.44);
            for (int k = 0; k < 3; k++)
            {
                double gy = top + height * (0.24 + 0.27 * k) + Math.Sin(t * 17.0 + k * 2.1) * 3.2;
                double gs = 4.2 + 2.2 * Math.Sin(t * 13.0 + k * 1.7);
                dc.DrawLine(_fxCrystalPen, new Point(edgeX - gs * 0.5 - k * 2.2, gy), new Point(edgeX + gs + 4, gy));
                dc.DrawLine(_fxCrystalPen, new Point(edgeX, gy - gs * 0.8), new Point(edgeX, gy + gs * 0.8));
            }
            dc.Pop();
        }

        // 标题落定后的镜面高光扫掠
        double tsq = (t - 0.88) / 0.46;
        if (tsq > 0 && tsq < 1)
        {
            double sw2 = titleW + titleFont * 0.8;
            double sx = left - 30 + EaseInOut(tsq) * (sw2 + 60);
            dc.PushClip(new RectangleGeometry(new Rect(sx, top, 46, height)));
            dc.PushOpacity(0.52 * Math.Sin(Math.PI * tsq));
            dc.DrawGeometry(_titleSheenBrush, null, _titleGeo);
            dc.Pop();
            dc.Pop();
        }

        // 标题下方冰蓝细线展开（两端星点）
        double ulp = Clamp01((t - 0.74) / 0.48);
        if (ulp > 0.004)
        {
            double ue = EaseOut(ulp);
            double half = (titleW * 0.52 + 8) * ue;
            double uy = titleTop + titleFont * 1.16;
            dc.PushOpacity(0.62 * ulp);
            dc.DrawLine(_titleUnderlinePen, new Point(cx - half, uy), new Point(cx + half, uy));
            dc.DrawEllipse(_fxBrushes[0], null, new Point(cx - half, uy), 1.9, 1.9);
            dc.DrawEllipse(_fxBrushes[0], null, new Point(cx + half, uy), 1.9, 1.9);
            dc.PushOpacity(0.5);
            dc.DrawEllipse(_dustGlow, null, new Point(cx, uy), 26, 7);
            dc.Pop();
            dc.Pop();
        }
        dc.Pop();
        dc.Pop();
    }

    private void DrawProgressBar(DrawingContext dc, double t, double inA)
    {
        double p = EaseInOut(Clamp01((t - BarBegin) / (BarEnd - BarBegin)));
        double x0 = cx - barW / 2;
        dc.PushOpacity(inA);
        dc.DrawLine(_barTrackPen, new Point(x0, barY), new Point(x0 + barW, barY));
        // 细刻度与端点微光（提升进度条的精密仪器质感）
        for (int i = 0; i <= 12; i++)
        {
            double tx = x0 + barW * i / 12.0;
            dc.DrawLine(_barTickPen, new Point(tx, barY + 9), new Point(tx, barY + 9 + (i % 3 == 0 ? 4.5 : 2.5)));
        }
        dc.DrawEllipse(_fxBrushes[0], null, new Point(x0, barY), 1.6, 1.6);
        dc.DrawEllipse(_fxBrushes[0], null, new Point(x0 + barW, barY), 1.6, 1.6);
        if (p > 0.004)
        {
            double x1 = x0 + barW * p;
            dc.DrawLine(_barFillGlowPen, new Point(x0, barY), new Point(x1, barY));
            dc.DrawLine(_barPen, new Point(x0, barY), new Point(x1, barY));

            // 流光带
            double shimmerPos = (t * 0.85) % 1.0;
            double bandW = Math.Min(70, barW * p);
            double bx = x0 - bandW + (barW * p + bandW * 2) * shimmerPos;
            var clip = new RectangleGeometry(new Rect(x0, barY - 5, barW * p, 10), 3, 3);
            dc.PushClip(clip);
            dc.PushOpacity(0.6);
            dc.DrawRectangle(_barShimmer, null, new Rect(bx, barY - 4, bandW, 8));
            dc.Pop();
            dc.Pop();

            var head = new Point(x1, barY);
            dc.DrawEllipse(_barHeadHalo, null, head, 6.5, 6.5);
            // 头端脉冲细环 + 星芒闪点
            double pr = 4.6 + 1.7 * Math.Sin(t * 7.2);
            dc.PushOpacity(0.78);
            dc.DrawEllipse(null, _barHeadRingPen, head, pr, pr);
            dc.Pop();
            dc.PushOpacity(0.62 + 0.28 * Math.Sin(t * 9.0));
            dc.DrawLine(_fxCrystalPen, new Point(x1 - 8, barY), new Point(x1 + 8, barY));
            dc.DrawLine(_fxCrystalPen, new Point(x1, barY - 8), new Point(x1, barY + 8));
            dc.Pop();
        }
        dc.Pop();
    }

    private void DrawQuote(DrawingContext dc, double t)
    {
        double qa = EaseOut((t - QuoteBegin) / QuoteDur);
        if (qa <= 0.004) return;
        double rise = (1 - qa) * 9.0;
        double breath = 0.88 + 0.12 * Math.Sin(t * 1.8 + 0.4);
        double quoteMidY = quoteY + quoteFont * 0.55;

        // 文字底部冷白柔光（提升底部大字层次）
        dc.PushOpacity(qa * breath * 0.62);
        dc.DrawEllipse(_quoteGlow, null, new Point(cx, quoteMidY + 2), quoteFont * 6.0, quoteFont * 1.45);
        dc.Pop();

        dc.PushOpacity(qa * breath);
        dc.PushTransform(new TranslateTransform(0, rise));
        for (int qi = 0; qi < _quoteChars.Count; qi++)
        {
            var (ft, x) = _quoteChars[qi];
            // 逐字微光波动（从左到右轻微亮度起伏）
            double shimmer = 0.80 + 0.20 * Math.Sin(t * 2.5 - x * 0.012);
            dc.PushOpacity(shimmer);
            dc.DrawText(ft, new Point(x, quoteY));
            dc.Pop();
        }
        dc.Pop();

        // 大字两侧的渐隐细线（与字高匹配）
        double lineY = quoteY + quoteFont * 0.62;
        double gap = quoteFont * 0.9;
        double leftEdge = _quoteChars[0].X - gap - (1 - qa) * 26;
        double rightEdge = _quoteChars[^1].X + _quoteChars[^1].Ft.Width + gap + (1 - qa) * 26;
        dc.DrawLine(_quoteLinePen, new Point(leftEdge - 74, lineY), new Point(leftEdge, lineY));
        dc.DrawLine(_quoteLinePen, new Point(rightEdge, lineY), new Point(rightEdge + 74, lineY));
        dc.Pop();
    }

    private void DrawRipple(DrawingContext dc, double t)
    {
        if (t < RippleAt) return;
        double q = Clamp01((t - RippleAt) / 0.38);
        if (q < 1)
        {
            double r = lw * (0.80 + 0.55 * EaseOut(q));
            // 涟漪中心柔光闪
            double flash = (1 - q) * (1 - q) * 0.24;
            if (flash > 0.01)
            {
                dc.PushOpacity(flash);
                dc.DrawEllipse(_dustGlow, null, new Point(cx, cyLogo), lw * 1.35, lw * 1.25);
                dc.Pop();
            }
            dc.PushOpacity((1 - q) * 0.50);
            dc.DrawEllipse(null, _ripplePen, new Point(cx, cyLogo), r, r);
            dc.Pop();
        }
        // 跟随的第二道细涟漪
        double q2 = (t - RippleAt - 0.07) / 0.40;
        if (q2 > 0 && q2 < 1)
        {
            double r2 = lw * (0.86 + 0.62 * EaseOut(q2));
            dc.PushOpacity((1 - q2) * 0.28);
            dc.DrawEllipse(null, _ripplePen2, new Point(cx, cyLogo), r2, r2);
            dc.Pop();
        }
    }

    // ---------- 工具 ----------
    private static T Freeze<T>(T obj) where T : Freezable { obj.Freeze(); return obj; }
    private static double Clamp01(double v) => v < 0 ? 0 : (v > 1 ? 1 : v);
    private static double EaseOut(double x) { x = Clamp01(x); return 1 - Math.Pow(1 - x, 3); }
    private static double EaseInOut(double x) { x = Clamp01(x); return x * x * (3 - 2 * x); }

    private static Brush MakeRadial(Color center, Color mid, Color edge)
    {
        var b = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        b.GradientStops.Add(new GradientStop(center, 0));
        b.GradientStops.Add(new GradientStop(mid, 0.45));
        b.GradientStops.Add(new GradientStop(edge, 1));
        b.Freeze();
        return b;
    }
}
