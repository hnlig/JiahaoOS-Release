using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using JiaohaoOS.Services;

namespace JiaohaoOS.Controls;

/// <summary>
/// Jiaohao OS 电影感开机动画（为核显低配机优化）：
/// 硬切闪白开场 + 速度斜坡推镜 + 径向粒子爆裂/拖尾冲刺 + 精确双笔 Logo 逐笔绘制 +
/// glitch 色散/横向切片、冲击波环、变形光斑耀斑、镜头震动 + 「JIA HAO」动能猛砸字标 +
/// 白闪收尾与宽银幕遮幅。单层自绘（OnRender），低优先级定时器 ≤30 FPS（低配 24 FPS），
/// 自适应粒子减半，逐帧零新建画笔/字形；总时长 3.85s，可点击 / 空格 / Esc 跳过。
/// </summary>
public sealed class SplashCanvas : FrameworkElement
{
    public const double TotalSeconds = 3.85;
    public event Action? Finished;

    // ---------- 时间轴 ----------
    private const double StrokeBegin = 0.24;
    private const double StrokeTotalSpan = 1.42;
    private const double RingBegin = 1.44, RingEnd = 2.10;
    private const double WordBegin = 1.94, WordStagger = 0.062, WordDur = 0.33;
    private const double SubtitleBegin = 2.62, ShineBegin = 2.56, ShineDur = 0.50;
    private const double DividerBegin = 2.68;
    private const double ChimeAt = 1.86;
    private const double OrbitBegin = 0.38;
    private const double LogoLock = 1.70, WordSlam = 1.98, ExitCut = 3.64;

    // ---------- Logo 笔画（精确几何见 LogoMark：大 W 四段 + 大 Λ 两段，与参考视频逐帧一致） ----------

    private static readonly string[] TokenPool =
    {
        "01", "10", "0x", "FF", "<>", "[]", "{}", "=>", "::", "&&", "//", "A7",
        "C:", "IO", "NTFS", "SYNC", "EXEC", "GL", "SCAN", "OS", "JIA", "HAO", "v2.1", "RAM"
    };

    private static readonly Color ColCyan = Color.FromRgb(0x22, 0xD3, 0xEE);
    private static readonly Color ColMint = Color.FromRgb(0x34, 0xD3, 0x99);
    private static readonly Color ColViolet = Color.FromRgb(0x8B, 0x5C, 0xF6);
    private static readonly Color ColPink = Color.FromRgb(0xFF, 0x6E, 0xC8);
    private static readonly Color ColRose = Color.FromRgb(0xFB, 0x71, 0x85);
    private static readonly Color ColWhite = Color.FromRgb(0xF5, 0xFA, 0xFF);
    private static readonly Color ColDim = Color.FromRgb(0x6E, 0x87, 0x9B);

    private static readonly Typeface MonoFace = new(new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface MonoBoldFace = new(new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface DisplayFace = new(new FontFamily("Segoe UI Black, Arial Black, Microsoft YaHei UI"),
        FontStyles.Italic, FontWeights.Black, FontStretches.Normal);

    private sealed class CodeToken
    {
        public FormattedText Text = null!;
        public double Angle, R0, R1, Delay, Dur, Swirl;
        public int Bucket;
    }

    private sealed class AmbientToken
    {
        public FormattedText Text = null!;
        public double X, Y, Vy, Alpha, Phase;
    }

    private sealed class LetterFx
    {
        public Geometry Geo = null!;
        public double Delay;
    }

    /// <summary>环绕 Logo 飘动的代码粒子（椭圆轨道 + 景深明暗 + 细轨迹）。</summary>
    private sealed class OrbitToken
    {
        public FormattedText Text = null!;
        public double Angle0, Radius, Omega, Phase, BaseAlpha;
        public int Bucket;
    }

    /// <summary>高速冲刺拖尾粒子（向中心汇聚的能量流光，用于速度感与爆裂剪辑）。</summary>
    private sealed class StreakFx
    {
        public double Angle, R0, R1, Delay, Dur, Trail, Swirl;
        public int Width, Bucket;
    }

    /// <summary>节拍冲击火花（Logo 锁定 / 字标猛砸 / 开场种子时向外迸射）。</summary>
    private sealed class SparkFx
    {
        public double Trigger, Angle, Dist, Len, Life, Width;
        public int Bucket;
    }

    private readonly Stopwatch _clock = new();
    private readonly Random _rng = new(20261224);
    private readonly List<CodeToken> _tokens = new();
    private readonly List<AmbientToken> _ambient = new();
    private readonly List<OrbitToken> _orbit = new();
    private readonly List<LetterFx> _letters = new();
    private readonly List<(double X, double Y, double Speed, double Phase, double R, int Bucket)> _dust = new();
    private readonly List<StreakFx> _streaks = new();
    private readonly List<SparkFx> _sparks = new();
    private readonly Point[][] _strokePts = new Point[LogoMark.Strokes.Length][];
    private readonly double[] _strokeCum = new double[LogoMark.Strokes.Length];
    private readonly double[] _strokeStart = new double[LogoMark.Strokes.Length];
    private readonly double[] _strokeDur = new double[LogoMark.Strokes.Length];
    private readonly Geometry[] _strokeFullGeos = new Geometry[LogoMark.Strokes.Length]; // 完成后的整笔缓存几何

    private bool _running, _finished, _cuePlayed, _sceneReady;

    /// <summary>是否被用户点击 / 空格 / Esc 跳过。</summary>
    public bool Skipped { get; private set; }
    private double _dpi = 1.0;
    private double _sceneW, _sceneH;

    // 场景几何
    private double W, H, L, cx, cy, strokeWidth, fontSize, wordTop, wordLeft, wordRight, progressY;
    private Pen _strokeCorePen = null!, _strokeGlowPen = null!, _strokeGlowPen2 = null!;
    private Pen _ringGlowPen = null!, _ringCorePen = null!;
    private Pen _wordGlowPen = null!, _wordGlowPen2 = null!;
    private Brush _ringBrush = null!, _wordGradient = null!, _progressGradient = null!;
    private Brush _whiteBrush = null!, _dimBrush = null!, _softCyan = null!;
    private Brush _bloomBrush = null!, _vignette = null!, _strokeHalo = null!, _progressHalo = null!;
    private Pen _centerRingPen = null!, _strokeTrailPen = null!, _shineStrokePen = null!, _shineStrokeCorePen = null!;
    private readonly Brush[] _satelliteBrushes = new Brush[3];
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
#if VARIANT_PALM_LOGO && INTRO_CODE
    // 代码版 Logo：复用视频成片同一份 CyberStormRenderer 实时绘制，时间轴对应 intro.mp4 的 5.10s 片段（8s 时间轴 2.9s–8.0s）
    private readonly IntroVideo.CyberStormRenderer _stormLive = new(1920, 1080);
    private const double StormOffset = 2.9, StormSeconds = 5.10;
#endif
    private double _lastTickMs;
    private double _minFrameMs = 28.0;
    private Brush _bgBrush = null!, _progressTextBrush = null!, _progressTrackBrush = null!;
    private int _lastPct = -1;
    private FormattedText? _progressFt;
    private readonly Pen[] _trailPens = new Pen[3];
    private readonly Pen[] _orbitTrailPens = new Pen[3];
    private readonly Brush[] _tokenBrushes = new Brush[3];
    private readonly Brush[] _dustBrushes = new Brush[3];
    private FormattedText _hudTl = null!, _hudBl = null!, _hudBr = null!, _subtitle = null!, _progressLabel = null!;

    // 电影感剪辑特效缓存（全部在场景构建时创建并冻结，逐帧零分配）
    private Geometry _logoFullGeo = null!;
    private Pen _glitchCyanPen = null!, _glitchPinkPen = null!, _glitchWhitePen = null!;
    private readonly Pen[] _streakCorePens = new Pen[6];
    private readonly Pen[] _streakGlowPens = new Pen[3];
    private readonly Pen[] _sparkPens = new Pen[3];
    private Pen _wordGhostCyanPen = null!, _wordGhostPinkPen = null!;
    private Pen _shockPen = null!, _shockPen2 = null!, _rayPen = null!;
    private Pen _strokePinkGlowPen = null!, _sheenStrokePen = null!, _sheenStrokeCorePen = null!;
    private Pen _reticlePen = null!, _reticlePenDim = null!, _dustGlintPen = null!;
    private Geometry _reticleGeo = null!;
    private Brush _wordFloorGlow = null!, _flashRadial = null!, _vShaft = null!, _cyanGlossBrush = null!;
    private readonly Brush[] _streakHeadHalos = new Brush[3];
    private Brush _whiteSoft = null!, _flashBrush = null!, _barBrush = null!, _scanBarCyan = null!, _scanBarPink = null!;
    private Brush _flareWide = null!, _flareGlow = null!, _flareCore = null!, _whipBrush = null!;
    private ScaleTransform _camScale = null!;
    private TranslateTransform _camMove = null!;
    private TransformGroup _camGroup = null!;
    private double _quality = 1.0;

    public SplashCanvas()
    {
        IsHitTestVisible = true;
        ClipToBounds = true;
        _camScale = new ScaleTransform(1, 1, 0, 0);
        _camMove = new TranslateTransform();
        _camGroup = new TransformGroup();
        _camGroup.Children.Add(_camScale);
        _camGroup.Children.Add(_camMove);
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
        // 低配模式（≤2 核 / ≤4.5 GB 内存）：帧间隔放宽到约 24 FPS，视觉时间轴不变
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

    /// <summary>跳过动画：立即结束并通知宿主执行转场（动画开始前忽略）。</summary>
    public void Skip()
    {
        if (!_running || _finished) return;
#if VARIANT_PALM_LOGO && INTRO_CODE
        return; // 代码版 Logo 与视频版一致：完整播放不可跳过
#endif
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
#if VARIANT_PALM_LOGO && INTRO_CODE
        double vms = _clock.Elapsed.TotalMilliseconds;
        if (vms >= StormSeconds * 1000.0) { Finish(); return; }
        if (vms - _lastTickMs < _minFrameMs) return;
        _lastTickMs = vms;
        InvalidateVisual();
        return;
#endif
        double ms = _clock.Elapsed.TotalMilliseconds;
        if (ms >= TotalSeconds * 1000.0) { Finish(); return; }
        // 核显低配自适应：若实际帧间隔 >58 ms（渲染跟不上）永久减半粒子密度（视觉风格不变）
        if (_lastTickMs > 0 && ms - _lastTickMs > 58.0)
        {
            // 核显低配自适应：粒子密度减半；若仍跟不上则把帧间隔放宽到 ≥22 FPS，避免阻塞输入/转场
            if (_quality > 0.62) _quality = 0.62;
            if (_timer.Interval.TotalMilliseconds < 45) _timer.Interval = TimeSpan.FromMilliseconds(45);
        }
        // 30 FPS 上限（Background 优先级在 CPU 繁忙时自动延后，不堆积帧）
        if (ms - _lastTickMs < _minFrameMs) return;
        _lastTickMs = ms;
        InvalidateVisual();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        _sceneReady = false;
        InvalidateVisual();
    }

    // =====================================================================
    //  场景构建（尺寸变化时重建缓存）
    // =====================================================================
    private void EnsureScene()
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 60 || h < 60) return;
        if (_sceneReady && Math.Abs(w - _sceneW) < 0.5 && Math.Abs(h - _sceneH) < 0.5) return;
        _sceneW = w;
        _sceneH = h;
        _dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        W = w; H = h;

        double minDim = Math.Min(w, h);
        L = Math.Clamp(minDim * 0.30, 230, 380);
        cx = w * 0.5;
        cy = h * 0.41;
        strokeWidth = Math.Max(9.0, L * 0.066);
        fontSize = Math.Clamp(L * 0.34, 58, 118);
        wordTop = cy + L * 0.5 + L * 0.19;
        progressY = h - 74;

        BuildStrokes();
        BuildPensAndBrushes();
        BuildTexts();
        _progressFt = null;
        _lastPct = -1;
        BuildTokens();
        BuildFxResources();
        _sceneReady = true;
    }

    private void BuildStrokes()
    {
        double totalLen = 0;
        for (int i = 0; i < LogoMark.Strokes.Length; i++)
        {
            var pts = LogoMark.MapStroke(LogoMark.Strokes[i], cx, cy, L);
            _strokePts[i] = pts;
            double len = 0;
            for (int j = 1; j < pts.Length; j++) len += (pts[j] - pts[j - 1]).Length;
            _strokeCum[i] = len;
            totalLen += len;
        }
        double cursor = StrokeBegin;
        for (int i = 0; i < _strokePts.Length; i++)
        {
            double dur = Math.Max(0.17, _strokeCum[i] / totalLen * StrokeTotalSpan);
            _strokeStart[i] = cursor;
            _strokeDur[i] = dur;
            cursor += dur * 0.93;
        }
        // 每段笔画的完整几何只构建一次：绘制完成后统一使用缓存几何 + 缩放变换
        for (int i = 0; i < _strokePts.Length; i++)
            _strokeFullGeos[i] = BuildPartialStroke(i, _strokeCum[i], 1.0);
        _logoFullGeo = LogoModelGeometry();
    }

    private Geometry LogoModelGeometry() => LogoMark.BuildGeometry(cx, cy, L);

    private void BuildPensAndBrushes()
    {
        _strokeCorePen = Freeze(new Pen(new SolidColorBrush(ColWhite), strokeWidth)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        _strokeGlowPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x3A, ColCyan.R, ColCyan.G, ColCyan.B)), strokeWidth * 2.0)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        _strokeGlowPen2 = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x66, ColCyan.R, ColCyan.G, ColCyan.B)), strokeWidth * 1.38)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });

        var ringBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        ringBrush.GradientStops.Add(new GradientStop(ColCyan, 0));
        ringBrush.GradientStops.Add(new GradientStop(ColViolet, 0.5));
        ringBrush.GradientStops.Add(new GradientStop(ColPink, 1));
        _ringBrush = Freeze(ringBrush);
        _ringGlowPen = Freeze(new Pen(WithAlpha(_ringBrush, 0x55), 5.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        _ringCorePen = Freeze(new Pen(_ringBrush, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });

        var wordBrush = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(wordLeft, 0),
            EndPoint = new Point(wordRight, 0)
        };
        wordBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x67, 0xE8, 0xF9), 0.00));
        wordBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x22, 0xD3, 0xEE), 0.22));
        wordBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0xA7, 0x8B, 0xFA), 0.55));
        wordBrush.GradientStops.Add(new GradientStop(ColPink, 0.82));
        wordBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xD1, 0xEC), 1.0));
        _wordGradient = Freeze(wordBrush);
        _wordGlowPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x55, ColPink.R, ColPink.G, ColPink.B)), Math.Max(2.2, fontSize * 0.036)));
        _wordGlowPen2 = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x22, ColCyan.R, ColCyan.G, ColCyan.B)), Math.Max(4.5, fontSize * 0.09)));

        var progressBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        progressBrush.GradientStops.Add(new GradientStop(ColCyan, 0));
        progressBrush.GradientStops.Add(new GradientStop(ColViolet, 0.55));
        progressBrush.GradientStops.Add(new GradientStop(ColPink, 1));
        _progressGradient = Freeze(progressBrush);

        _bgBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x04, 0x07, 0x0B)));
        _progressTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x7E, 0x98, 0xAE)));
        _progressTrackBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x15, 0x26, 0x36)));
        _whiteBrush = Freeze(new SolidColorBrush(ColWhite));
        _dimBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0x8A, 0xA3, 0xB8)));
        _softCyan = Freeze(new SolidColorBrush(Color.FromArgb(0xAA, 0x67, 0xE8, 0xF9)));

        _strokeHalo = MakeHalo(Color.FromArgb(0xCC, 0xE6, 0xFA, 0xFF), Color.FromArgb(0x66, 0x22, 0xD3, 0xEE), Color.FromArgb(0x00, 0x22, 0xD3, 0xEE));
        _progressHalo = MakeHalo(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x55, 0xFF, 0x6E, 0xC8), Color.FromArgb(0x00, 0xFF, 0x6E, 0xC8));
        _centerRingPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x55, 0x22, 0xD3, 0xEE)), 1));
        _strokeTrailPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x88, 0x67, 0xE8, 0xF9)), strokeWidth * 1.15)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        _satelliteBrushes[0] = Freeze(new SolidColorBrush(ColCyan));
        _satelliteBrushes[1] = Freeze(new SolidColorBrush(ColPink));
        _satelliteBrushes[2] = Freeze(new SolidColorBrush(ColWhite));
        _shineStrokePen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xAA, 0xFF, 0x8F, 0xE0)), strokeWidth * 2.1)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        _shineStrokeCorePen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xDD, 0xFF, 0xD1, 0xEC)), strokeWidth * 0.82)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });

        _tokenBrushes[0] = Freeze(new SolidColorBrush(Color.FromArgb(0xE8, 0x67, 0xE8, 0xF9)));
        _tokenBrushes[1] = Freeze(new SolidColorBrush(Color.FromArgb(0xDD, 0x34, 0xD3, 0x99)));
        _tokenBrushes[2] = Freeze(new SolidColorBrush(Color.FromArgb(0xDD, 0xC4, 0xB5, 0xFD)));
        _dustBrushes[0] = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0x67, 0xE8, 0xF9)));
        _dustBrushes[1] = Freeze(new SolidColorBrush(Color.FromArgb(0xAA, 0x34, 0xD3, 0x99)));
        _dustBrushes[2] = Freeze(new SolidColorBrush(Color.FromArgb(0xBB, 0xFF, 0xFF, 0xFF)));

        _trailPens[0] = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x66, ColCyan.R, ColCyan.G, ColCyan.B)), 1));
        _trailPens[1] = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x66, ColMint.R, ColMint.G, ColMint.B)), 1));
        _trailPens[2] = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x66, 0xC4, 0xB5, 0xFD)), 1));
        _orbitTrailPens[0] = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x55, 0x67, 0xE8, 0xF9)), 1.1));
        _orbitTrailPens[1] = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x55, 0x34, 0xD3, 0x99)), 1.1));
        _orbitTrailPens[2] = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x55, 0xC4, 0xB5, 0xFD)), 1.1));

        var bloom = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = new Point(cx, cy),
            GradientOrigin = new Point(cx, cy),
            RadiusX = L * 1.05,
            RadiusY = L * 1.05
        };
        bloom.GradientStops.Add(new GradientStop(Color.FromArgb(0x3A, 0x67, 0xE8, 0xF9), 0.0));
        bloom.GradientStops.Add(new GradientStop(Color.FromArgb(0x20, 0x8B, 0x5C, 0xF6), 0.42));
        bloom.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x04, 0x07, 0x0B), 1.0));
        _bloomBrush = Freeze(bloom);

        var vig = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.45),
            GradientOrigin = new Point(0.5, 0.45),
            RadiusX = 0.80,
            RadiusY = 0.78
        };
        vig.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x04, 0x07, 0x0B), 0.52));
        vig.GradientStops.Add(new GradientStop(Color.FromArgb(0x66, 0x02, 0x04, 0x08), 0.85));
        vig.GradientStops.Add(new GradientStop(Color.FromArgb(0xE6, 0x01, 0x02, 0x05), 1.0));
        _vignette = Freeze(vig);

        // 尘埃粒子
        _dust.Clear();
        for (int i = 0; i < 64; i++)
        {
            _dust.Add((_rng.NextDouble() * W, _rng.NextDouble() * H,
                0.25 + _rng.NextDouble() * 0.7, _rng.NextDouble() * Math.PI * 2,
                0.55 + _rng.NextDouble() * 1.35, _rng.Next(3)));
        }
    }

    private void BuildFxResources()
    {
        // ===== 电影感剪辑特效资源（场景构建时一次创建并冻结，逐帧零分配） =====
        _glitchCyanPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xB8, 0x22, 0xD3, 0xEE)), strokeWidth * 1.05)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        _glitchPinkPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xB8, 0xFF, 0x2E, 0x64)), strokeWidth * 1.05)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        _glitchWhitePen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF)), strokeWidth * 1.08)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });

        Color[] streakCols = { ColWhite, ColCyan, ColPink };
        for (int b = 0; b < 3; b++)
        {
            double w = strokeWidth * (b == 0 ? 0.10 : 0.13);
            var cb = streakCols[b];
            _streakCorePens[b * 2] = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xE0, cb.R, cb.G, cb.B)), w)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            _streakCorePens[b * 2 + 1] = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xCC, cb.R, cb.G, cb.B)), w * 1.7f)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            _streakGlowPens[b] = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x40, cb.R, cb.G, cb.B)), w * 4.2f)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            _sparkPens[b] = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xE0, cb.R, cb.G, cb.B)), Math.Max(1.2, strokeWidth * 0.09))
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        }
        _wordGhostCyanPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xD8, 0x22, 0xD3, 0xEE)), Math.Max(1.8, fontSize * 0.040))
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        _wordGhostPinkPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xD8, 0xFF, 0x2E, 0x64)), Math.Max(1.8, fontSize * 0.040))
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        _shockPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xE6, 0xE6, 0xFA, 0xFF)), Math.Max(2.2, L * 0.010)));
        _shockPen2 = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x66, 0x22, 0xD3, 0xEE)), Math.Max(5.0, L * 0.022)));
        _rayPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xAA, 0xBF, 0xE9, 0xFF)), Math.Max(1.4, L * 0.006)));
        _whiteSoft = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0xF2, 0xFB, 0xFF)));
        _flashBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)));
        _barBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x00, 0x00, 0x00)));
        _scanBarCyan = Freeze(new SolidColorBrush(Color.FromArgb(0xB0, 0x22, 0xD3, 0xEE)));
        _scanBarPink = Freeze(new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0x2E, 0x64)));

        static Brush MakeFlare(byte a)
        {
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x22, 0xD3, 0xEE), 0));
            g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(a * 0.75), 0x22, 0xD3, 0xEE), 0.22));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(a, 0xFF, 0xFF, 0xFF), 0.5));
            g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(a * 0.75), 0xFF, 0x6E, 0xC8), 0.78));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0x6E, 0xC8), 1));
            g.Freeze();
            return g;
        }
        _flareWide = MakeFlare(0x38);
        _flareGlow = MakeFlare(0x78);
        _flareCore = MakeFlare(0xEE);

        var whip = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        whip.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xBF, 0xE9, 0xFF), 0));
        whip.GradientStops.Add(new GradientStop(Color.FromArgb(0x55, 0xBF, 0xE9, 0xFF), 0.4));
        whip.GradientStops.Add(new GradientStop(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF), 0.55));
        whip.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0x6E, 0xC8), 1));
        whip.Freeze();
        _whipBrush = whip;

        // ===== 精修层：霓虹锁边、二次青色扫光、HUD 刻度环、字标落地辉光、星芒尘埃、镜头光轴 =====
        _strokePinkGlowPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0x4D, 0x8D)), strokeWidth * 2.3)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        _sheenStrokePen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xAA, 0x67, 0xE8, 0xF9)), strokeWidth * 2.1)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        _sheenStrokeCorePen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xDD, 0xE6, 0xFB, 0xFF)), strokeWidth * 0.82)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        _dustGlintPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xE0, 0xE6, 0xFA, 0xFF)), Math.Max(0.9, L * 0.0032))
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        _cyanGlossBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0xE0, 0xFB, 0xFF)));

        _reticlePen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x66, 0x8F, 0xD8, 0xFF)), Math.Max(1.0, L * 0.0034))
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        _reticlePenDim = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0x67, 0xE8, 0xF9)), Math.Max(1.0, L * 0.0030)));

        // HUD 刻度环几何：半径 0.94L，每 6° 一刻度，每 30° 加长
        double retR = L * 0.94;
        var ret = new StreamGeometry();
        using (var ctx = ret.Open())
        {
            for (int i = 0; i < 60; i++)
            {
                double a = i * Math.PI * 2 / 60;
                double inR = retR + (i % 5 == 0 ? L * 0.006 : L * 0.018);
                double outR = retR + (i % 5 == 0 ? L * 0.040 : L * 0.028);
                ctx.BeginFigure(new Point(cx + Math.Cos(a) * inR, cy + Math.Sin(a) * inR), false, false);
                ctx.LineTo(new Point(cx + Math.Cos(a) * outR, cy + Math.Sin(a) * outR), true, true);
            }
        }
        ret.Freeze();
        _reticleGeo = ret;

        _wordFloorGlow = MakeHalo(Color.FromArgb(0x55, 0x8B, 0x5C, 0xF6), Color.FromArgb(0x26, 0x22, 0xD3, 0xEE), Color.FromArgb(0x00, 0x22, 0xD3, 0xEE));
        _flashRadial = MakeHalo(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x55, 0xCF, 0xE9, 0xFF), Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF));
        _vShaft = MakeHalo(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x55, 0x8F, 0xE0, 0xFF), Color.FromArgb(0x00, 0x22, 0xD3, 0xEE));

        Color[] headCols = { Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), Color.FromArgb(0xFF, 0x67, 0xE8, 0xF9), Color.FromArgb(0xFF, 0xFF, 0x6E, 0xC8) };
        for (int b = 0; b < 3; b++)
        {
            var hc = headCols[b];
            _streakHeadHalos[b] = MakeHalo(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x99, hc.R, hc.G, hc.B), Color.FromArgb(0x00, hc.R, hc.G, hc.B));
        }
    }

    private void BuildTexts()
    {
        // 艺术字 "JIA HAO"：逐字几何，共用绝对坐标渐变
        _letters.Clear();
        string[] letters = { "J", "I", "A", "H", "A", "O" };
        double[] gaps = { 0.05, 0.07, 0.36, 0.07, 0.08 };
        var fts = new FormattedText[letters.Length];
        double total = 0;
        for (int i = 0; i < letters.Length; i++)
        {
            fts[i] = new FormattedText(letters[i], CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                DisplayFace, fontSize, Brushes.White, _dpi);
            total += fts[i].WidthIncludingTrailingWhitespace + (i < gaps.Length ? gaps[i] * fontSize : 0);
        }
        double italicLead = fontSize * 0.10;
        wordLeft = cx - total * 0.5 - italicLead;
        wordRight = cx + total * 0.5 + italicLead;
        double x = wordLeft + italicLead;
        // 先确定 wordRight 供渐变（BuildPensAndBrushes 先于本方法调用，需要修正渐变范围）
        RebuildWordGradient();
        for (int i = 0; i < letters.Length; i++)
        {
            var geo = fts[i].BuildGeometry(new Point(x, wordTop));
            geo.Freeze();
            _letters.Add(new LetterFx { Geo = geo, Delay = WordBegin + i * WordStagger });
            x += fts[i].WidthIncludingTrailingWhitespace + (i < gaps.Length ? gaps[i] * fontSize : 0);
        }

        _subtitle = new FormattedText("JIAOHAO OS   //   FULL-SCREEN TERMINAL   //   v2.1",
            CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoFace, 11.5,
            new SolidColorBrush(Color.FromArgb(0xFF, 0x9D, 0xB4, 0xC6)), _dpi);

        _hudTl = new FormattedText("JIAOHAO OS  //  BOOT SEQUENCE", CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, MonoBoldFace, 10, new SolidColorBrush(Color.FromArgb(0xFF, 0x4C, 0x68, 0x80)), _dpi);
        _hudBl = new FormattedText("LOCAL ENGINE  ·  NO NETWORK  ·  v2.1", CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, MonoFace, 10, new SolidColorBrush(Color.FromArgb(0xFF, 0x4C, 0x68, 0x80)), _dpi);
        _hudBr = new FormattedText("SECURE LOGO SEQUENCE  ·  PLEASE WAIT", CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, MonoBoldFace, 10, new SolidColorBrush(Color.FromArgb(0xFF, 0x5E, 0x7C, 0x95)), _dpi);
        _progressLabel = new FormattedText("", CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, MonoFace, 10, new SolidColorBrush(Color.FromArgb(0xFF, 0x7E, 0x98, 0xAE)), _dpi);
    }

    private void RebuildWordGradient()
    {
        var b = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(wordLeft, 0),
            EndPoint = new Point(wordRight, 0)
        };
        b.GradientStops.Add(new GradientStop(Color.FromRgb(0x67, 0xE8, 0xF9), 0.00));
        b.GradientStops.Add(new GradientStop(Color.FromRgb(0x22, 0xD3, 0xEE), 0.22));
        b.GradientStops.Add(new GradientStop(Color.FromRgb(0xA7, 0x8B, 0xFA), 0.55));
        b.GradientStops.Add(new GradientStop(ColPink, 0.82));
        b.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xD1, 0xEC), 1.0));
        _wordGradient = Freeze(b);
    }

    private void BuildTokens()
    {
        _tokens.Clear();
        double minDim = Math.Min(W, H);
        int count = 46;
        for (int i = 0; i < count; i++)
        {
            string s = TokenPool[_rng.Next(TokenPool.Length)];
            int bucket = _rng.Next(3);
            double size = 10.5 + _rng.NextDouble() * 4.5;
            var ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                MonoBoldFace, size, _tokenBrushes[bucket], _dpi);
            _tokens.Add(new CodeToken
            {
                Text = ft,
                Angle = _rng.NextDouble() * Math.PI * 2,
                R0 = minDim * (0.42 + _rng.NextDouble() * 0.36),
                R1 = L * (0.52 + _rng.NextDouble() * 0.16),
                Delay = 0.34 + _rng.NextDouble() * 1.18,
                Dur = 0.92 + _rng.NextDouble() * 0.55,
                Swirl = (_rng.NextDouble() * 2 - 1) * 1.0,
                Bucket = bucket
            });
        }

        _ambient.Clear();
        for (int i = 0; i < 12; i++)
        {
            string s = TokenPool[_rng.Next(TokenPool.Length)];
            var ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                MonoFace, 9.5 + _rng.NextDouble() * 3, new SolidColorBrush(Color.FromArgb(0x66, 0x67, 0xE8, 0xF9)), _dpi);
            _ambient.Add(new AmbientToken
            {
                Text = ft,
                X = _rng.NextDouble() * W,
                Y = _rng.NextDouble() * H,
                Vy = 10 + _rng.NextDouble() * 22,
                Alpha = 0.10 + _rng.NextDouble() * 0.14,
                Phase = _rng.NextDouble() * Math.PI * 2
            });
        }

        // 环绕 Logo 飘动的代码粒子（30 个，椭圆轨道 + 景深明暗 + 拖尾）
        _orbit.Clear();
        string[] orbitPool =
        {
            "01", "10", "0x", "FF", "<>", "{}", "[]", "=>", "::", "&&", "//", "JIA", "HAO", "OS",
            "A7", "C:", "IO", "NTFS", "SYNC", "EXEC", "GL", "RAM", "SCAN", "v2.1", "RUN", "EOF", "SI", "PS"
        };
        for (int i = 0; i < 30; i++)
        {
            string s = orbitPool[_rng.Next(orbitPool.Length)];
            int bucket = _rng.Next(3);
            double size = 9.0 + _rng.NextDouble() * 4.5;
            var ft = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                MonoBoldFace, size, _tokenBrushes[bucket], _dpi);
            double dir = _rng.NextDouble() < 0.5 ? -1 : 1;
            double radius = L * (0.64 + _rng.NextDouble() * 0.58);
            _orbit.Add(new OrbitToken
            {
                Text = ft,
                Angle0 = _rng.NextDouble() * Math.PI * 2,
                Radius = radius,
                Omega = dir * (0.22 + _rng.NextDouble() * 0.42) * (L / Math.Max(1.0, radius)),
                Phase = _rng.NextDouble() * Math.PI * 2,
                BaseAlpha = 0.38 + _rng.NextDouble() * 0.34,
                Bucket = bucket
            });
        }

        // 冲刺拖尾粒子：高速射向 Logo 的能量流光（核显/降载时按 stride 减半）
        _streaks.Clear();
        for (int i = 0; i < 64; i++)
        {
            _streaks.Add(new StreakFx
            {
                Angle = _rng.NextDouble() * Math.PI * 2,
                R0 = minDim * (0.64 + _rng.NextDouble() * 0.52),
                R1 = L * (0.50 + _rng.NextDouble() * 0.10),
                Delay = _rng.NextDouble() * 1.36,
                Dur = 0.42 + _rng.NextDouble() * 0.48,
                Width = _rng.NextDouble() < 0.32 ? 1 : 0,
                Trail = 0.85 + _rng.NextDouble() * 1.35,
                Swirl = (_rng.NextDouble() * 2 - 1) * 0.55,
                Bucket = _rng.Next(3)
            });
        }

        // 节拍火花：开场种子（0.04s）· Logo 锁定（1.70s）· 字标猛砸（1.98s）
        _sparks.Clear();
        double[] triggers = { 0.04, LogoLock, WordSlam };
        int[] perBurst = { 16, 34, 20 };
        for (int bi = 0; bi < triggers.Length; bi++)
        {
            for (int i = 0; i < perBurst[bi]; i++)
            {
                _sparks.Add(new SparkFx
                {
                    Trigger = triggers[bi] + _rng.NextDouble() * 0.035,
                    Angle = _rng.NextDouble() * Math.PI * 2,
                    Dist = L * (0.36 + _rng.NextDouble() * 0.72),
                    Len = L * (0.10 + _rng.NextDouble() * 0.26),
                    Life = 0.26 + _rng.NextDouble() * 0.26,
                    Width = _rng.NextDouble(),
                    Bucket = _rng.Next(3)
                });
            }
        }
    }

    /// <summary>环绕 Logo 飘动的代码粒子（透视椭圆轨道，前后景明暗与大小感，带轨道拖尾）。</summary>
    private void DrawOrbitTokens(DrawingContext dc, double t)
    {
        double fadeIn = EaseOut((t - OrbitBegin) / 0.7);
        if (fadeIn <= 0.005 || _orbit.Count == 0) return;
        double fadeLate = 1.0 - 0.5 * EaseInOut((t - 2.55) / 0.85);
        int ostep = _quality < 0.85 ? 2 : 1;
        for (int oi = 0; oi < _orbit.Count; oi += ostep)
        {
            var o = _orbit[oi];
            double ang = o.Angle0 + o.Omega * t;
            double depth = Math.Sin(ang); // -1 远 → +1 近
            double rx = o.Radius * 1.16;
            double ry = o.Radius * 0.74;
            double x = cx + Math.Cos(ang) * rx;
            double y = cy + depth * ry;
            double twinkle = 0.72 + 0.28 * Math.Sin(t * 1.5 + o.Phase);
            double alpha = o.BaseAlpha * fadeIn * fadeLate * (0.48 + 0.52 * (0.5 + 0.5 * depth)) * twinkle;
            if (alpha <= 0.015) continue;

            double angPrev = ang - Math.Sign(o.Omega) * 0.22;
            var prev = new Point(cx + Math.Cos(angPrev) * rx, cy + Math.Sin(angPrev) * ry);
            dc.PushOpacity(alpha * 0.5);
            dc.DrawLine(_orbitTrailPens[o.Bucket], prev, new Point(x, y));
            dc.Pop();

            dc.PushOpacity(alpha);
            dc.DrawText(o.Text, new Point(x - o.Text.Width / 2, y - o.Text.Height / 2));
            dc.Pop();
        }
    }

    // =====================================================================
    //  渲染
    // =====================================================================
#if VARIANT_PALM_LOGO && INTRO_CODE
    private void DrawStormLive(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 2 || h < 2) return;
        dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, w, h));
        double sc = Math.Min(w / 1920.0, h / 1080.0);
        double ox = (w - 1920 * sc) / 2.0, oy = (h - 1080 * sc) / 2.0;
        double el = Math.Min(_clock.Elapsed.TotalSeconds, StormSeconds);
        dc.PushTransform(new TranslateTransform(ox, oy));
        dc.PushTransform(new ScaleTransform(sc, sc));
        _stormLive.DrawFrame(dc, StormOffset + el);
        dc.Pop();
        dc.Pop();
    }
#endif

    protected override void OnRender(DrawingContext dc)
    {
#if VARIANT_PALM_LOGO && INTRO_CODE
        base.OnRender(dc);
        DrawStormLive(dc);
        return;
#endif
        base.OnRender(dc);
        EnsureScene();
        if (!_sceneReady) return;
        double t = _running || _finished ? _clock.Elapsed.TotalSeconds : 0;
        if (_finished) t = Math.Max(t, TotalSeconds);

        // 背景（不参与镜头缩放）
        dc.DrawRectangle(_bgBrush, null, new Rect(0, 0, W, H));
        dc.DrawRectangle(_vignette, null, new Rect(0, 0, W, H));

        // 摄影机：开场速度斜坡推镜（1.38→1.0）+ 节拍冲击推拉 + 衰减抖动
        double zoom = 1.38 - 0.38 * EaseOut(Clamp01(t / 0.52));
        zoom += 0.045 * Pulse(t, LogoLock, 0.105) + 0.030 * Pulse(t, WordSlam, 0.09) + 0.020 * Pulse(t, ExitCut, 0.09);
        zoom -= 0.018 * EaseOut(Clamp01((t - 3.45) / 0.40));
        double shakeAmp = (5.2 * Pulse(t, LogoLock, 0.065) + 3.4 * Pulse(t, WordSlam, 0.055) + 3.8 * Pulse(t, ExitCut, 0.06)) * (L / 324.0);
        _camScale.CenterX = cx;
        _camScale.CenterY = cy;
        _camScale.ScaleX = zoom;
        _camScale.ScaleY = zoom;
        _camMove.X = shakeAmp * Math.Sin(t * 149.0);
        _camMove.Y = shakeAmp * Math.Cos(t * 127.0);

        dc.PushTransform(_camGroup);
        DrawBloom(dc, t);
        DrawDust(dc, t);
        DrawAmbientTokens(dc, t);
        DrawStreaks(dc, t);
        DrawLogoStrokes(dc, t);
        DrawRing(dc, t);
        DrawOrbitTokens(dc, t);
        DrawCodeConverge(dc, t);
        DrawLogoGlitch(dc, t);
        DrawShockFx(dc, t);
        DrawWordmark(dc, t);
        DrawSubtitleAndDivider(dc, t);
        dc.Pop();

        DrawForegroundFx(dc, t);
        DrawHud(dc, t);
        DrawProgress(dc, t);

        if (!_cuePlayed && t >= ChimeAt && !_finished)
        {
            _cuePlayed = true;
            SoundEngine.Play(SoundEngine.Kind.FlexOn, enhanced: true);
        }
    }

    private void DrawBloom(DrawingContext dc, double t)
    {
        double fadeIn = EaseOut(t / 0.75);
        double pulse = 0.78 + 0.22 * Math.Sin(t * 2.4);
        double pop = 0;
        if (t > 1.72) pop += 0.55 * Math.Exp(-Math.Pow((t - 1.86) / 0.18, 2));
        if (t > 2.0) pop += 0.35 * Math.Exp(-Math.Pow((t - 2.08) / 0.16, 2));
        if (t > 3.15) pop += 0.5 * Math.Exp(-Math.Pow((t - 3.28) / 0.14, 2));
        dc.PushOpacity(Math.Min(1.0, fadeIn * (0.75 + pop) + pop * 0.4));
        dc.DrawRectangle(_bloomBrush, null, new Rect(0, 0, W, H));
        dc.Pop();

        // 中心呼吸圆
        double ringFade = Clamp01((t - 0.1) / 0.5) * (1 - Clamp01((t - 1.4) / 0.5) * 0.7);
        if (ringFade > 0.01)
        {
            double r = L * (0.92 + 0.03 * Math.Sin(t * 3.1));
            dc.PushOpacity(ringFade * 0.5);
            dc.DrawEllipse(null, _centerRingPen, new Point(cx, cy), r, r);
            dc.Pop();
        }

        // 精密 HUD 刻度环（缓慢旋转 + 反向细环，增强高级科技质感）
        double retA = EaseOut((t - 0.80) / 0.9) * (0.42 + 0.14 * Math.Sin(t * 1.7));
        retA *= 1 - 0.55 * EaseIn(Clamp01((t - 3.42) / 0.30));
        if (retA > 0.01)
        {
            double rot = t * 4.2;
            dc.PushOpacity(retA);
            dc.PushTransform(new RotateTransform(rot, cx, cy));
            dc.DrawEllipse(null, _reticlePenDim, new Point(cx, cy), L * 0.94, L * 0.94);
            dc.DrawGeometry(null, _reticlePen, _reticleGeo);
            dc.Pop();
            dc.Pop();

            dc.PushOpacity(retA * 0.42);
            dc.PushTransform(new RotateTransform(-rot * 0.55, cx, cy));
            dc.DrawEllipse(null, _reticlePen, new Point(cx, cy), L * 1.38, L * 1.38);
            dc.Pop();
            dc.Pop();
        }
    }

    private void DrawDust(DrawingContext dc, double t)
    {
        double fade = EaseOut((t - 0.15) / 0.6);
        if (fade <= 0) return;
        int dstep = _quality < 0.85 ? 2 : 1;
        for (int di = 0; di < _dust.Count; di += dstep)
        {
            var d = _dust[di];
            double x = (d.X + Math.Sin(t * 0.5 + d.Phase) * 12) % W;
            double y = (d.Y - t * d.Speed * 9) % H;
            if (y < 0) y += H;
            double tw = 0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(t * (0.9 + d.Speed) + d.Phase));
            dc.PushOpacity(fade * tw * 0.8);
            dc.DrawEllipse(_dustBrushes[d.Bucket], null, new Point(x, y), d.R, d.R);
            dc.Pop();
            // 部分尘埃加十字星芒闪烁，增强粒子精致感（低配自动跳过）
            if (_quality >= 0.85 && di % 6 == 0)
            {
                double g = 2.6 + 2.0 * (0.5 + 0.5 * Math.Sin(t * 1.9 + d.Phase));
                dc.PushOpacity(fade * tw * 0.55);
                dc.DrawLine(_dustGlintPen, new Point(x - g, y), new Point(x + g, y));
                dc.DrawLine(_dustGlintPen, new Point(x, y - g), new Point(x, y + g));
                dc.Pop();
            }
        }
    }

    private void DrawAmbientTokens(DrawingContext dc, double t)
    {
        double fade = EaseOut((t - 0.2) / 0.7);
        if (fade <= 0) return;
        int astep = _quality < 0.85 ? 2 : 1;
        for (int ai = 0; ai < _ambient.Count; ai += astep)
        {
            var a = _ambient[ai];
            double y = (a.Y - t * a.Vy) % H;
            if (y < -30) y += H + 60;
            double alpha = a.Alpha * (0.65 + 0.35 * Math.Sin(t * 1.2 + a.Phase)) * fade;
            dc.PushOpacity(alpha);
            dc.DrawText(a.Text, new Point(a.X, y));
            dc.Pop();
        }
    }

    private void DrawLogoStrokes(DrawingContext dc, double t)
    {
        if (t < StrokeBegin - 0.02) return;

        // 结束时 Logo 轻微呼吸
        double pop = 1.0;
        if (t > 1.78 && t < 2.30)
        {
            double x = (t - 1.78) / 0.52;
            pop = 1.0 + Math.Sin(Math.PI * x) * 0.055 * (1 - x * 0.3);
        }
        else if (t > 2.30) pop = 1.0 + 0.008 * Math.Sin((t - 2.3) * 2.6);

        double neonEdge = 0.65 * Pulse(t, LogoLock, 0.11) + 0.50 * Pulse(t, WordSlam, 0.08) + 0.35 * Pulse(t, ExitCut, 0.075);
        bool scaled = Math.Abs(pop - 1.0) > 0.0005;
        Transform? popT = scaled ? new ScaleTransform(pop, pop, cx, cy) : null;

        for (int i = 0; i < _strokePts.Length; i++)
        {
            double local = (t - _strokeStart[i]) / _strokeDur[i];
            if (local <= 0) continue;
            double p = Clamp01(local);
            bool done = p >= 1;

            if (done)
            {
                // 已完成笔画：复用整笔缓存几何（弹出/呼吸缩放通过一次变换实现，避免逐帧重建 StreamGeometry）
                var full = _strokeFullGeos[i];
                if (scaled) dc.PushTransform(popT!);
                DrawStrokeLayers(dc, full, neonEdge);
                if (scaled) dc.Pop();
                continue;
            }

            double dist = EaseInOut(p) * _strokeCum[i];
            var geo = BuildPartialStroke(i, dist, pop);
            DrawStrokeLayers(dc, geo, neonEdge);

            // 笔尖光点 + 拖尾
            var head = HeadAt(i, dist, pop);
            var trail = BuildPartialStroke(i, Math.Max(0, dist - Math.Min(140, _strokeCum[i] * 0.35)), pop, dist);
            dc.DrawGeometry(null, _strokeTrailPen, trail);
            dc.DrawEllipse(_strokeHalo, null, head, strokeWidth * 1.25, strokeWidth * 1.25);
        }

        // 完成后沿笔画扫过一道霓虹粉高光（仅覆盖笔画本身，不产生任何矩形色块）
        if (t > 1.64 && t < 2.26)
        {
            double q = (t - 1.64) / 0.62;
            double bandX = cx - L * 0.74 + q * L * 1.48;
            double a = Math.Sin(Math.PI * q);
            if (a > 0.01)
            {
                var clip = new RectangleGeometry(new Rect(bandX - 58, cy - L * 0.85, 116, L * 1.70));
                dc.PushClip(clip);
                dc.PushOpacity(a);
                for (int i = 0; i < _strokePts.Length; i++)
                {
                    double local = (t - _strokeStart[i]) / _strokeDur[i];
                    if (local < 1) continue;
                    if (scaled) dc.PushTransform(popT!);
                    dc.DrawGeometry(null, _shineStrokePen, _strokeFullGeos[i]);
                    dc.PushOpacity(0.85);
                    dc.DrawGeometry(null, _shineStrokeCorePen, _strokeFullGeos[i]);
                    dc.Pop();
                    if (scaled) dc.Pop();
                }
                dc.Pop();
                dc.Pop();
            }
        }

        // 第二次冷青扫光（字标登场后沿笔画反向掠过，保持画面持续呼吸）
        double sq = (t - 2.86) / 0.50;
        if (sq > 0 && sq < 1)
        {
            double bandX = cx + L * 0.74 - sq * L * 1.48;
            double a = Math.Sin(Math.PI * sq);
            if (a > 0.01)
            {
                var clip2 = new RectangleGeometry(new Rect(bandX - 44, cy - L * 0.85, 88, L * 1.70));
                dc.PushClip(clip2);
                dc.PushOpacity(a * 0.9);
                for (int i = 0; i < _strokePts.Length; i++)
                {
                    double local = (t - _strokeStart[i]) / _strokeDur[i];
                    if (local < 1) continue;
                    if (scaled) dc.PushTransform(popT!);
                    dc.DrawGeometry(null, _sheenStrokePen, _strokeFullGeos[i]);
                    dc.PushOpacity(0.85);
                    dc.DrawGeometry(null, _sheenStrokeCorePen, _strokeFullGeos[i]);
                    dc.Pop();
                    if (scaled) dc.Pop();
                }
                dc.Pop();
                dc.Pop();
            }
        }
    }

    private void DrawStrokeLayers(DrawingContext dc, Geometry geo, double neonEdge)
    {
        dc.DrawGeometry(null, _strokeGlowPen, geo);
        dc.DrawGeometry(null, _strokeGlowPen2, geo);
        if (neonEdge > 0.02)
        {
            dc.PushOpacity(neonEdge);
            dc.DrawGeometry(null, _strokePinkGlowPen, geo);
            dc.Pop();
        }
        dc.DrawGeometry(null, _strokeCorePen, geo);
    }

    private Geometry BuildPartialStroke(int idx, double dist, double scale)
    {
        var pts = _strokePts[idx];
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            Point P(Point q) => new(cx + (q.X - cx) * scale, cy + (q.Y - cy) * scale);
            ctx.BeginFigure(P(pts[0]), false, false);
            double acc = 0;
            for (int j = 1; j < pts.Length; j++)
            {
                double seg = (pts[j] - pts[j - 1]).Length;
                if (dist >= acc + seg)
                {
                    ctx.LineTo(P(pts[j]), true, true);
                    acc += seg;
                }
                else
                {
                    double rest = Math.Max(0, dist - acc) / seg;
                    var e = new Point(pts[j - 1].X + (pts[j].X - pts[j - 1].X) * rest,
                        pts[j - 1].Y + (pts[j].Y - pts[j - 1].Y) * rest);
                    ctx.LineTo(P(e), true, true);
                    break;
                }
            }
        }
        geo.Freeze();
        return geo;
    }

    private Geometry BuildPartialStroke(int idx, double fromDist, double scale, double toDist)
    {
        var pts = _strokePts[idx];
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            Point P(Point q) => new(cx + (q.X - cx) * scale, cy + (q.Y - cy) * scale);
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
                    if (!started) { ctx.BeginFigure(P(p1), false, false); started = true; }
                    ctx.LineTo(P(p2), true, true);
                }
                acc += seg;
                if (acc >= toDist) break;
            }
        }
        geo.Freeze();
        return geo;
    }

    private Point HeadAt(int idx, double dist, double scale)
    {
        var pts = _strokePts[idx];
        double acc = 0;
        for (int j = 1; j < pts.Length; j++)
        {
            double seg = (pts[j] - pts[j - 1]).Length;
            if (dist <= acc + seg || j == pts.Length - 1)
            {
                double r = Math.Min(1, Math.Max(0, (dist - acc) / seg));
                var e = new Point(pts[j - 1].X + (pts[j].X - pts[j - 1].X) * r, pts[j - 1].Y + (pts[j].Y - pts[j - 1].Y) * r);
                return new Point(cx + (e.X - cx) * scale, cy + (e.Y - cy) * scale);
            }
            acc += seg;
        }
        return new Point(cx, cy);
    }

    private void DrawRing(DrawingContext dc, double t)
    {
        if (t < RingBegin) return;
        double R = L * 0.66;
        double baseAngle = -90;
        double sweep, alpha;
        if (t < RingEnd)
        {
            double p = EaseInOut((t - RingBegin) / (RingEnd - RingBegin));
            sweep = 330 * p;
            alpha = Clamp01(p * 4) * 0.75;
        }
        else
        {
            sweep = 330;
            double fade = t > 2.6 ? Math.Max(0.22, 0.75 - (t - 2.6) * 0.35) : 0.75;
            alpha = fade;
            baseAngle += (t - RingEnd) * 34.0;
        }
        if (sweep > 0.5)
        {
            double a1 = (baseAngle) * Math.PI / 180.0;
            double a2 = (baseAngle + sweep) * Math.PI / 180.0;
            var p1 = new Point(cx + R * Math.Cos(a1), cy + R * Math.Sin(a1));
            var p2 = new Point(cx + R * Math.Cos(a2), cy + R * Math.Sin(a2));
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(p1, false, false);
                ctx.ArcTo(p2, new Size(R, R), 0, sweep > 180, SweepDirection.Clockwise, true, true);
            }
            geo.Freeze();

            dc.PushOpacity(alpha);
            dc.DrawGeometry(null, _ringGlowPen, geo);
            dc.DrawGeometry(null, _ringCorePen, geo);
            dc.Pop();
        }

        // 轨道卫星点
        if (t > 1.72)
        {
            double a0 = (t - 1.72) * 1.25;
            for (int i = 0; i < 3; i++)
            {
                double ang = a0 + i * Math.PI * 2 / 3;
                var p = new Point(cx + R * Math.Cos(ang), cy + R * Math.Sin(ang));
                dc.PushOpacity(0.85);
                dc.DrawEllipse(_satelliteBrushes[i], null, p, 2.6, 2.6);
                dc.Pop();
            }
        }
    }

    private void DrawCodeConverge(DrawingContext dc, double t)
    {
        if (t < 0.3 || t > 2.3) return;
        int tstep = _quality < 0.85 ? 2 : 1;
        for (int ti = 0; ti < _tokens.Count; ti += tstep)
        {
            var tk = _tokens[ti];
            double p = (t - tk.Delay) / tk.Dur;
            if (p <= 0 || p >= 1) continue;
            double ease = p * p;
            double radius = tk.R0 + (tk.R1 - tk.R0) * ease;
            double ang = tk.Angle + tk.Swirl * p;
            double x = cx + radius * Math.Cos(ang);
            double y = cy + radius * Math.Sin(ang) * 0.92;
            double alpha = Math.Sin(Math.PI * Math.Min(1, p)) * 0.9;
            if (alpha <= 0.01) continue;

            // 拖尾
            double pPrev = Math.Max(0, p - 0.07);
            double easePrev = pPrev * pPrev;
            double radiusPrev = tk.R0 + (tk.R1 - tk.R0) * easePrev;
            double angPrev = tk.Angle + tk.Swirl * pPrev;
            var prev = new Point(cx + radiusPrev * Math.Cos(angPrev), cy + radiusPrev * Math.Sin(angPrev) * 0.92);
            dc.PushOpacity(alpha * 0.55);
            dc.DrawLine(_trailPens[tk.Bucket], prev, new Point(x, y));
            dc.Pop();

            dc.PushOpacity(alpha);
            dc.DrawText(tk.Text, new Point(x - tk.Text.Width / 2, y - tk.Text.Height / 2));
            dc.Pop();
        }
    }

    private void DrawWordmark(DrawingContext dc, double t)
    {
        if (t < WordBegin) return;
        double midY = wordTop + fontSize * 0.52;

        // 字标底部落地霓虹辉光（青紫渐变倒影氛围）
        double floorIn = EaseOut((t - (WordBegin + 0.05)) / 0.32);
        if (floorIn > 0.01)
        {
            double floorPulse = 0.55 + 0.45 * Math.Sin(t * 2.2);
            double fw = (wordRight - wordLeft) * 0.60;
            double fh = fontSize * 0.145;
            dc.PushOpacity(floorIn * (0.42 + floorPulse * 0.42) * (1 - 0.6 * EaseIn(Clamp01((t - 3.5) / 0.34))));
            dc.DrawEllipse(_wordFloorGlow, null, new Point(cx, wordTop + fontSize * 0.94), fw, fh);
            dc.Pop();
        }

        for (int i = 0; i < _letters.Count; i++)
        {
            var lf = _letters[i];
            double local = (t - lf.Delay) / WordDur;
            if (local <= 0) continue;
            double p = Clamp01(local);
            bool landed = p >= 1.0;
            double eased = landed ? 1.0 : EaseOut(local);
            double alpha = landed ? 1.0 : Clamp01(p * 4.5);
            double yoff = landed ? 0.0 : (1 - eased) * fontSize * 0.18;
            // 动能猛砸：0.52 → 1.0，带 BackOut 回弹超调（剪辑感核心节拍）
            double slam = landed ? 1.0 : 0.52 + 0.48 * BackOut(p);

            bool pushedA = alpha < 0.999;
            if (pushedA) dc.PushOpacity(alpha);
            bool pushedY = yoff > 0.01;
            if (pushedY) dc.PushTransform(new TranslateTransform(0, yoff));
            bool pushedS = Math.Abs(slam - 1.0) > 0.0005;
            if (pushedS) dc.PushTransform(new ScaleTransform(slam, slam, cx, midY));

            // 入场瞬间 RGB 色散残影（落定后不再计算）
            if (!landed && p < 0.80)
            {
                double sp = fontSize * 0.085 * (1 - eased);
                if (sp > 0.35)
                {
                    dc.PushOpacity(0.66 * (1 - p / 0.80));
                    dc.PushTransform(new TranslateTransform(-sp, 0));
                    dc.DrawGeometry(null, _wordGhostCyanPen, lf.Geo);
                    dc.Pop();
                    dc.PushTransform(new TranslateTransform(sp, 0));
                    dc.DrawGeometry(null, _wordGhostPinkPen, lf.Geo);
                    dc.Pop();
                    dc.Pop();
                }
            }

            dc.DrawGeometry(null, _wordGlowPen2, lf.Geo);
            dc.DrawGeometry(null, _wordGlowPen, lf.Geo);
            dc.DrawGeometry(_wordGradient, null, lf.Geo);
            // 单字猛砸落定瞬间的白色高光闪击（回弹超调点 p≈0.58）
            if (!landed && p > 0.05 && p < 0.95)
            {
                double hit = Math.Exp(-Math.Pow((p - 0.58) / 0.15, 2));
                if (hit > 0.03)
                {
                    dc.PushOpacity(hit * 0.80);
                    dc.DrawGeometry(_whiteBrush, null, lf.Geo);
                    dc.Pop();
                }
            }
            if (pushedS) dc.Pop();
            if (pushedY) dc.Pop();
            if (pushedA) dc.Pop();
        }

        // 斜向扫光
        double sp2 = (t - ShineBegin) / ShineDur;
        if (sp2 > 0 && sp2 < 1)
        {
            double wordW = wordRight - wordLeft;
            double bx = wordLeft - 90 + sp2 * (wordW + 180);
            dc.PushClip(new RectangleGeometry(new Rect(bx, wordTop - fontSize * 0.28, 70, fontSize * 1.34)));
            dc.PushOpacity(0.85 * Math.Sin(Math.PI * sp2));
            foreach (var lf in _letters) dc.DrawGeometry(_whiteBrush, null, lf.Geo);
            dc.Pop();
            dc.Pop();
        }

        // 第二道冷青镜面高光（反向回扫，衔接收尾节拍）
        double gq = (t - 2.98) / 0.46;
        if (gq > 0 && gq < 1)
        {
            double wordW = wordRight - wordLeft;
            double bx = wordRight + 70 - gq * (wordW + 140);
            dc.PushClip(new RectangleGeometry(new Rect(bx, wordTop - fontSize * 0.26, 46, fontSize * 1.30)));
            dc.PushOpacity(0.55 * Math.Sin(Math.PI * gq));
            foreach (var lf in _letters) dc.DrawGeometry(_cyanGlossBrush, null, lf.Geo);
            dc.Pop();
            dc.Pop();
        }

        // 字标下方斜切能量线：随猛砸展开后瞬灭
        double lp = (t - (WordBegin + 0.15)) / 0.30;
        if (lp > 0 && lp < 1)
        {
            double hw = (wordRight - wordLeft) * 0.46 * EaseOut(lp);
            dc.PushOpacity((1 - lp) * 0.85);
            dc.DrawRoundedRectangle(_whiteSoft, null,
                new Rect(cx - hw, midY + fontSize * 0.44, hw * 2, 2.2), 1, 1);
            dc.Pop();
        }
    }

    private void DrawSubtitleAndDivider(DrawingContext dc, double t)
    {
        // 分隔细线
        if (t > DividerBegin)
        {
            double p = EaseOut((t - DividerBegin) / 0.42);
            double fullW = (wordRight - wordLeft) * 0.92;
            double half = fullW * 0.5 * p;
            if (half > 1)
            {
                dc.PushOpacity(0.85 * p);
                dc.DrawRoundedRectangle(_progressGradient, null,
                    new Rect(cx - half, wordTop + fontSize * 1.09, half * 2, 1.6), 1, 1);
                dc.Pop();
            }
        }

        // 副标题
        double s = (t - SubtitleBegin) / 0.40;
        if (s > 0)
        {
            double eased = EaseOut(s);
            dc.PushOpacity(eased);
            var p = new Point(cx - _subtitle.Width / 2, wordTop + fontSize * 1.09 + 14 + (1 - eased) * 8);
            dc.DrawText(_subtitle, p);
            dc.Pop();
        }
    }

    // ===== 电影感剪辑特效（粒子/镜头/色散/闪白/遮幅；资源全部预缓存，低配自适应减半） =====
    private static double Pulse(double t, double center, double sigma)
    {
        double d = (t - center) / sigma;
        return Math.Exp(-d * d);
    }

    private static double Hash(int a, int b)
    {
        unchecked
        {
            uint h = (uint)(a * 374761393 + b * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFFu) / 16777215.0;
        }
    }

    private double ImpactNoise(double t) => Math.Min(1.0,
        Pulse(t, LogoLock, 0.075) + 0.75 * Pulse(t, WordSlam, 0.055) + 0.55 * Pulse(t, ExitCut, 0.07));

    private void DrawStreaks(DrawingContext dc, double t)
    {
        if (t < 0.02 || t > 2.05) return;
        int step = _quality < 0.85 ? 2 : 1;
        for (int i = 0; i < _streaks.Count; i += step)
        {
            var st = _streaks[i];
            double local = (t - st.Delay) / st.Dur;
            if (local <= 0 || local >= 1) continue;
            double p = local * local * (3 - 2 * local);
            double rad = st.R0 + (st.R1 - st.R0) * p;
            double ang = st.Angle + st.Swirl * local;
            double x = cx + Math.Cos(ang) * rad;
            double y = cy + Math.Sin(ang) * rad * 0.92;
            double tailRad = rad + st.Trail * L * (0.10 + 0.16 * (1 - local));
            double ang2 = ang + 0.035 * st.Swirl;
            var tail = new Point(cx + Math.Cos(ang2) * tailRad, cy + Math.Sin(ang2) * tailRad * 0.92);
            double alpha = Math.Pow(Math.Sin(Math.PI * local), 0.75);
            dc.PushOpacity(alpha * 0.72);
            dc.DrawLine(_streakGlowPens[st.Bucket], tail, new Point(x, y));
            dc.Pop();
            dc.PushOpacity(alpha);
            dc.DrawLine(_streakCorePens[st.Bucket * 2 + st.Width], tail, new Point(x, y));
            dc.Pop();
        }
    }

    private void DrawLogoGlitch(DrawingContext dc, double t)
    {
        if (t < 1.60) return;
        double g = ImpactNoise(t);
        if (g < 0.05) return;
        int frame = (int)(t * 30);
        double split = (3.0 + 12.0 * g) * (L / 324.0);
        dc.PushOpacity(0.80 * g);
        dc.PushTransform(new TranslateTransform(-split, 0));
        dc.DrawGeometry(null, _glitchCyanPen, _logoFullGeo);
        dc.Pop();
        dc.PushTransform(new TranslateTransform(split, 0));
        dc.DrawGeometry(null, _glitchPinkPen, _logoFullGeo);
        dc.Pop();
        dc.Pop();

        if (g > 0.32)
        {
            int bands = _quality < 0.85 ? 1 : (g > 0.65 ? 3 : 2);
            for (int k = 0; k < bands; k++)
            {
                double r1 = Hash(k * 7 + 1, frame + 3);
                double r2 = Hash(k * 5 + 2, frame + 11);
                double r3 = Hash(k * 3 + 5, frame + 17);
                double y = cy + (r1 * 2 - 1) * L * 0.50;
                double bh = L * (0.045 + r2 * 0.065);
                double shift = (r3 * 2 - 1) * L * 0.16 * g;
                dc.PushClip(new RectangleGeometry(new Rect(cx - L * 0.72, y, L * 1.44, bh)));
                dc.PushTransform(new TranslateTransform(shift, 0));
                dc.PushOpacity(0.92);
                dc.DrawGeometry(null, _glitchWhitePen, _logoFullGeo);
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }
        }
    }

    private void DrawShockFx(DrawingContext dc, double t)
    {
        DrawShockRing(dc, t, LogoLock, 0.46, 0.0);
        DrawShockRing(dc, t, WordSlam, 0.42, 0.06);
        DrawImpactRays(dc, t, LogoLock, 30, 0.34, L * 1.05);
        DrawImpactRays(dc, t, WordSlam, 18, 0.30, L * 0.85);

        int step = _quality < 0.85 ? 2 : 1;
        for (int i = 0; i < _sparks.Count; i += step)
        {
            var sp = _sparks[i];
            double local = (t - sp.Trigger) / sp.Life;
            if (local <= 0 || local >= 1) continue;
            double q = 1 - Math.Pow(1 - local, 2.4);
            double r1 = sp.Dist * q;
            double r2 = r1 - sp.Len * (0.35 + 0.65 * q) * (1 - local * 0.5);
            if (r2 < L * 0.18) r2 = L * 0.18;
            var p1 = new Point(cx + Math.Cos(sp.Angle) * r1, cy + Math.Sin(sp.Angle) * r1 * 0.92);
            var p2 = new Point(cx + Math.Cos(sp.Angle) * r2, cy + Math.Sin(sp.Angle) * r2 * 0.92);
            dc.PushOpacity(Math.Pow(1 - local, 1.6) * 0.95);
            dc.DrawLine(_sparkPens[sp.Bucket], p2, p1);
            dc.Pop();
        }
    }

    private void DrawShockRing(DrawingContext dc, double t, double trigger, double dur, double delay)
    {
        double local = (t - trigger - delay) / dur;
        if (local <= 0 || local >= 1) return;
        double e = EaseOut(local);
        double r = L * (0.34 + 1.18 * e);
        double alpha = (1 - local) * (1 - local);
        dc.PushOpacity(alpha * 0.85);
        dc.DrawEllipse(null, _shockPen2, new Point(cx, cy), r, r * 0.94);
        dc.DrawEllipse(null, _shockPen, new Point(cx, cy), r * 0.985, r * 0.925);
        dc.Pop();
        // 内部回声细环（增强冲击波层次）
        dc.PushOpacity(alpha * 0.42);
        dc.DrawEllipse(null, _shockPen, new Point(cx, cy), r * 0.78, r * 0.735);
        dc.Pop();
    }

    private void DrawImpactRays(DrawingContext dc, double t, double trigger, int count, double dur, double maxR)
    {
        double local = (t - trigger) / dur;
        if (local <= 0 || local >= 1) return;
        double e = EaseOut(local);
        double alpha = Math.Pow(1 - local, 1.7);
        int step = _quality < 0.85 ? 2 : 1;
        int frame = (int)(trigger * 30);
        dc.PushOpacity(alpha * 0.9);
        for (int i = 0; i < count; i += step)
        {
            double ang = (i + Hash(i, frame) * 0.7) / count * Math.PI * 2;
            double inner = L * (0.36 + 0.60 * e + Hash(i + 9, frame) * 0.16);
            double len = L * (0.10 + 0.34 * e * (0.5 + Hash(i + 3, frame) * 0.7));
            double outer = Math.Min(maxR * 1.35, inner + len);
            var p1 = new Point(cx + Math.Cos(ang) * inner, cy + Math.Sin(ang) * inner * 0.92);
            var p2 = new Point(cx + Math.Cos(ang) * outer, cy + Math.Sin(ang) * outer * 0.92);
            dc.DrawLine(_rayPen, p1, p2);
        }
        dc.Pop();
    }

    private void DrawForegroundFx(DrawingContext dc, double t)
    {
        // 1) 变形光斑（横向拉丝耀斑）——开场 / Logo 锁定 / 字标猛砸 / 收尾切入
        double flare = Pulse(t, 0.05, 0.08) + Pulse(t, LogoLock, 0.085) + 0.72 * Pulse(t, WordSlam, 0.065) + 0.5 * Pulse(t, ExitCut, 0.07);
        if (flare > 0.03)
        {
            double sx = 0.35 + 0.95 * Math.Min(1, flare * 1.6);
            dc.PushOpacity(Math.Min(1, flare * 1.15));
            dc.PushTransform(new TranslateTransform(0, cy));
            dc.PushTransform(new ScaleTransform(sx, 1, 0, 0));
            dc.DrawRectangle(_flareWide, null, new Rect(-W * 0.56, -34, W * 1.12, 68));
            dc.DrawRectangle(_flareGlow, null, new Rect(-W * 0.56, -13, W * 1.12, 26));
            dc.DrawRectangle(_flareCore, null, new Rect(-W * 0.56, -2.6, W * 1.12, 5.2));
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }

        // 1b) 垂直镜头光轴（Logo 锁定 / 字标猛砸瞬间的纵向拉丝炫光）
        double shaft = Pulse(t, LogoLock, 0.09) + 0.72 * Pulse(t, WordSlam, 0.062);
        if (shaft > 0.03)
        {
            double shW = L * (0.040 + 0.024 * Math.Min(1, shaft));
            double shH = L * 1.18;
            dc.PushOpacity(Math.Min(1, shaft * 0.95));
            dc.DrawEllipse(_vShaft, null, new Point(cx, cy), shW, shH);
            dc.Pop();
        }

        // 2) 甩镜光带（Logo 锁定后 → 字标猛砸的转节奏切点）
        double wp = (t - 1.74) / 0.34;
        if (wp > 0 && wp < 1)
        {
            double wx = -W * 0.2 + EaseInOut(wp) * (W * 1.3);
            double bandW = W * 0.11;
            dc.PushOpacity(Math.Sin(Math.PI * wp) * 0.85);
            dc.PushTransform(new TranslateTransform(wx - bandW * 0.5, 0));
            dc.DrawRectangle(_whipBrush, null, new Rect(0, 0, bandW, H));
            dc.Pop();
            dc.Pop();
        }

        // 3) Glitch 横向扫描条（配合色散节拍）
        double g = ImpactNoise(t);
        if (g > 0.30)
        {
            int frame = (int)(t * 30);
            int bars = _quality < 0.85 ? 2 : (g > 0.7 ? 5 : 3);
            for (int k = 0; k < bars; k++)
            {
                double r1 = Hash(k * 11 + 1, frame + 5);
                double r2 = Hash(k * 13 + 7, frame + 9);
                double bh = 2.0 + r2 * r2 * L * 0.035 * g;
                double by = r1 * H * 0.86 + H * 0.04;
                dc.PushOpacity(g * (0.35 + 0.5 * r2));
                dc.DrawRectangle((k & 1) == 0 ? _scanBarCyan : _scanBarPink, null,
                    new Rect(0, by, W * (0.20 + 0.55 * r2), bh));
                dc.Pop();
            }
        }

        // 4) 冲击闪白（开场帧 / Logo 锁定 / 字标猛砸 / 收尾切入）
        double flash = 0.92 * Pulse(t, 0.03, 0.07) + 0.68 * Pulse(t, LogoLock, 0.062)
                     + 0.46 * Pulse(t, WordSlam, 0.048) + 0.34 * Pulse(t, ExitCut, 0.055)
                     + 0.30 * EaseIn(Clamp01((t - 3.64) / 0.20));
        flash = Math.Min(0.92, flash);
        if (flash > 0.02)
        {
            dc.PushOpacity(flash);
            dc.DrawRectangle(_flashBrush, null, new Rect(0, 0, W, H));
            dc.PushOpacity(0.70);
            dc.DrawRectangle(_flashRadial, null, new Rect(0, 0, W, H));
            dc.Pop();
            dc.Pop();
        }

        // 5) 宽银幕遮幅（开场拉开，结尾合拢）
        double gate = Math.Min(1.0, Math.Max(0.0,
            (1 - EaseOut(Clamp01(t / 0.46))) + EaseIn(Clamp01((t - 3.44) / 0.38))));
        if (gate > 0.01)
        {
            double bh = H * 0.070 * gate;
            dc.DrawRectangle(_barBrush, null, new Rect(0, 0, W, bh));
            dc.DrawRectangle(_barBrush, null, new Rect(0, H - bh, W, bh));
        }
    }

    private void DrawHud(DrawingContext dc, double t)
    {
        double hud = EaseOut((t - 0.25) / 0.6);
        if (hud <= 0) return;
        dc.PushOpacity(hud * 0.85);
        dc.DrawText(_hudTl, new Point(34, 28));
        dc.DrawText(_hudBl, new Point(34, H - 42));
        dc.Pop();

        double hint = Clamp01((t - 0.9) / 0.6);
        if (hint > 0)
        {
            dc.PushOpacity(hint * 0.8);
            dc.DrawText(_hudBr, new Point(W - _hudBr.Width - 34, H - 42));
            dc.Pop();
        }
    }

    private void DrawProgress(DrawingContext dc, double t)
    {
        double fade = EaseOut((t - 0.45) / 0.6);
        if (fade <= 0) return;
        double p = Clamp01(t / (TotalSeconds - 0.18));
        int pct = (int)Math.Round(p * 100);
        // 百分比文本按整数值缓存，避免每帧新建 FormattedText / 画刷
        if (pct != _lastPct || _progressFt is null)
        {
            _lastPct = pct;
            _progressFt = new FormattedText($"INITIALIZING SYSTEM  ·  {pct:D2}%",
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoFace, 10, _progressTextBrush, _dpi);
        }
        var ft = _progressFt;
        double barW = 280, barX = cx - barW / 2;
        dc.PushOpacity(fade);
        dc.DrawText(ft, new Point(cx - ft.Width / 2, progressY - 20));

        // 轨道
        dc.DrawRoundedRectangle(_progressTrackBrush, null,
            new Rect(barX, progressY, barW, 2), 1, 1);
        double fw = barW * p;
        if (fw > 1)
        {
            dc.DrawRoundedRectangle(_progressGradient, null, new Rect(barX, progressY, fw, 2), 1, 1);
            // 头端光点
            var head = new Point(barX + fw, progressY + 1);
            dc.DrawEllipse(_progressHalo, null, head, 6, 6);
        }
        dc.Pop();
    }

    // ---------- 工具 ----------
    private static T Freeze<T>(T obj) where T : Freezable { obj.Freeze(); return obj; }

    private static Brush MakeHalo(Color center, Color mid, Color edge)
    {
        var b = new RadialGradientBrush { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5), RadiusX = 0.5, RadiusY = 0.5 };
        b.GradientStops.Add(new GradientStop(center, 0));
        b.GradientStops.Add(new GradientStop(mid, 0.45));
        b.GradientStops.Add(new GradientStop(edge, 1));
        b.Freeze();
        return b;
    }

    private static Brush WithAlpha(Brush src, byte alpha)
    {
        var g = (LinearGradientBrush)src;
        var b = new LinearGradientBrush
        {
            StartPoint = g.StartPoint,
            EndPoint = g.EndPoint,
            GradientStops =
            {
                new GradientStop(Color.FromArgb(alpha, g.GradientStops[0].Color.R, g.GradientStops[0].Color.G, g.GradientStops[0].Color.B), g.GradientStops[0].Offset),
                new GradientStop(Color.FromArgb(alpha, g.GradientStops[1].Color.R, g.GradientStops[1].Color.G, g.GradientStops[1].Color.B), g.GradientStops[1].Offset),
                new GradientStop(Color.FromArgb(alpha, g.GradientStops[2].Color.R, g.GradientStops[2].Color.G, g.GradientStops[2].Color.B), g.GradientStops[2].Offset)
            }
        };
        return b;
    }

    private static double Clamp01(double v) => v < 0 ? 0 : (v > 1 ? 1 : v);
    private static double EaseOut(double x) { x = Clamp01(x); return 1 - Math.Pow(1 - x, 3); }
    private static double EaseIn(double x) { x = Clamp01(x); return x * x; }
    private static double EaseInOut(double x) { x = Clamp01(x); return x * x * (3 - 2 * x); }
    private static double BackOut(double x)
    {
        x = Clamp01(x);
        const double c1 = 1.70158, c3 = c1 + 1;
        double u = x - 1;
        return 1 + c3 * u * u * u + c1 * u * u;
    }
}
