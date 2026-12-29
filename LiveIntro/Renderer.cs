using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using JiaohaoOS.Controls;

namespace IntroVideo;

/// <summary>赛博故障风暴 · 8 秒开场动画离线渲染器（1920×1080 设计坐标，按渲染分辨率等比缩放）。</summary>
internal sealed class CyberStormRenderer
{
    private const double DW = 1920, DH = 1080;
    private const double Beat = 0.58;
    private const double PhaseCut = 2.90, FinaleAt = 6.96, FinalHit = 7.54, Duration = 8.0;

    private readonly int _pxW, _pxH;
    private readonly double _s;

    // ---------- 调色板 ----------
    private static readonly Color ColWhite = Color.FromRgb(0xF5, 0xFA, 0xFF);
    private static readonly Color ColCyan = Color.FromRgb(0x22, 0xD3, 0xEE);
    private static readonly Color ColIce = Color.FromRgb(0x67, 0xE8, 0xF9);
    private static readonly Color ColPink = Color.FromRgb(0xFF, 0x2E, 0x88);
    private static readonly Color ColHot = Color.FromRgb(0xFF, 0x6E, 0xC8);
    private static readonly Color ColViolet = Color.FromRgb(0x8B, 0x5C, 0xF6);
    private static readonly Color ColMint = Color.FromRgb(0x34, 0xD3, 0x99);

    private static readonly Typeface FaceBlack = new(new FontFamily("Segoe UI Black, Arial Black, Microsoft YaHei UI"),
        FontStyles.Italic, FontWeights.Black, FontStretches.Normal);
    private static readonly Typeface FaceTitle = new(new FontFamily("Segoe UI Semibold, Microsoft YaHei UI, Segoe UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface FaceMono = new(new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface FaceMonoBold = new(new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface FaceQuote = new(new FontFamily("Microsoft YaHei UI, Segoe UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    // ---------- 布局常量 ----------
    private const double BootCx = 960, BootLogoCY = 368, BootL = 300, BootSw = 20;
    private const double HeroCx = 960, HeroLogoCY = 398, HeroL = 336, HeroSw = 24;
    private const double WordFont = 122, WordTop = 620;

    // ---------- Logo ----------
    private readonly LogoRig _bootLogo;
    private readonly LogoRig _heroLogo;

    // ---------- 文字与几何 ----------
    private readonly Geometry[] _bootTitles = new Geometry[4];
    private readonly Geometry _quoteGeo, _finaleQuoteGeo;
    private readonly Geometry _wordGeo;
    private readonly Geometry[] _wordLetterGeos;
    private readonly double _wordMidY;
    private readonly double _wordLeft, _wordRight;
    private readonly FormattedText _subtitleFt, _finalSubtitleFt, _hudTl, _hudBl, _hudBr, _finaleTag;
    private readonly FormattedText[] _bootLogFts;
    private readonly double[] _bootLogTimes = { 0.16, 0.58, 0.92, 1.16, 1.74 };
    private readonly string[] _bootLogStrings =
    {
        "[ OK ] KERNEL // CYBER CORE ONLINE",
        "[ OK ] GPU STORM PIPELINE READY",
        "[ >> ] INJECTING NEON SHADERS",
        "[ OK ] GLITCH SHIELD ARMED",
        "[ OK ] AUDIO STREAM LOCKED"
    };

    // ---------- 画笔/画刷 ----------
    private readonly Brush _bgBrush, _vigBrush, _flashRadial, _wordGrad, _titleGrad, _quoteGrad, _progressGrad;
    private readonly Brush _bloomCyan, _bloomPink, _bloomViolet, _beamGrad1, _beamGrad2, _bandGradCyan, _bandGradPink;
    private readonly Brush _brushWhite, _brushWhiteSoft, _brushCyan, _brushCyanSoft, _brushPink, _brushPinkSoft, _brushMint;
    private readonly Pen _gridPen, _gridPenPink, _scanPen, _hudPen, _hudPenPink, _cornerPen, _bracketPen;
    private readonly Pen _rayPen, _sparkGlowPen, _sparkCorePen, _headPen, _streakGlowPen, _streakCorePen;
    private readonly Pen _retPen, _retPenPink, _ringCorePen, _ringGlowPen, _ringEchoPen, _progressTrackPen;
    private readonly Pen _wordGlowPink, _wordGlowCyan, _wordGlowWide, _quoteGlowCyan, _quoteGlowPink;
    private readonly Pen _titleGlowCyan, _titleGlowPink, _titleGhostCyan, _titleGhostPink;
    private readonly Pen _sheenStrokePen, _sheenCorePen, _quoteLinePen;
    private readonly Brush _flareWide, _flareCore, _vShaft;
    private readonly Geometry _scanGeo, _raysGeo, _raysGeo2, _bootReticleGeo, _heroReticleGeo1, _heroReticleGeo2;
    private readonly BitmapSource[] _grain = new BitmapSource[2];
    private readonly Brush[] _tokenBrushes = new Brush[3];
    private readonly FormattedText[] _tokens = new FormattedText[28];
    private readonly Brush[] _sparkBrushes = new Brush[3];
    private readonly Pen[] _sparkPens = new Pen[3];
    private readonly Pen _orbitTrailPen;

    // ---------- 粒子 ----------
    private readonly (double X, double Y, double R, double Phase, double Speed, int Bucket)[] _dust = new (double, double, double, double, double, int)[96];
    private readonly StreakFx[] _streaks = new StreakFx[48];
    private readonly SparkFx[] _sparks;
    private readonly OrbitTok[] _orbit = new OrbitTok[26];
    private readonly ConvergeTok[] _converge = new ConvergeTok[40];
    private readonly Random _rng = new(20261226);

    // 轨道卫星
    private readonly (double A0, double A1, double Phase, int Bucket)[] _edgeTok = new (double, double, double, int)[3];

    public CyberStormRenderer(int pixelWidth, int pixelHeight)
    {
        _pxW = pixelWidth;
        _pxH = pixelHeight;
        _s = pixelWidth / DW;
        _bootLogo = new LogoRig(BootCx, BootLogoCY, BootL, BootSw);
        _heroLogo = new LogoRig(HeroCx, HeroLogoCY, HeroL, HeroSw);

        _bgBrush = Freeze(new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
            GradientStops =
            {
                new GradientStop(Color.FromRgb(0x06, 0x08, 0x12), 0),
                new GradientStop(Color.FromRgb(0x03, 0x04, 0x0A), 0.55),
                new GradientStop(Color.FromRgb(0x06, 0x02, 0x10), 1)
            }
        });
        var vig = new RadialGradientBrush { Center = new Point(0.5, 0.46), GradientOrigin = new Point(0.5, 0.46), RadiusX = 0.78, RadiusY = 0.80 };
        vig.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x00, 0x00, 0x00), 0.42));
        vig.GradientStops.Add(new GradientStop(Color.FromArgb(0x66, 0x02, 0x02, 0x08), 0.78));
        vig.GradientStops.Add(new GradientStop(Color.FromArgb(0xF2, 0x01, 0x01, 0x04), 1));
        _vigBrush = Freeze(vig);

        _flashRadial = MakeHalo(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x55, 0xCF, 0xE9, 0xFF), Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF));
        _bloomCyan = MakeHalo(Color.FromArgb(0x60, 0x22, 0xD3, 0xEE), Color.FromArgb(0x20, 0x22, 0xD3, 0xEE), Color.FromArgb(0x00, 0x22, 0xD3, 0xEE));
        _bloomPink = MakeHalo(Color.FromArgb(0x66, 0xFF, 0x2E, 0x88), Color.FromArgb(0x22, 0xFF, 0x2E, 0x88), Color.FromArgb(0x00, 0xFF, 0x2E, 0x88));
        _bloomViolet = MakeHalo(Color.FromArgb(0x55, 0x8B, 0x5C, 0xF6), Color.FromArgb(0x1C, 0x8B, 0x5C, 0xF6), Color.FromArgb(0x00, 0x8B, 0x5C, 0xF6));

        _brushWhite = SB(ColWhite);
        _brushWhiteSoft = SB(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF));
        _brushCyan = SB(ColCyan);
        _brushCyanSoft = SB(Color.FromArgb(0xCC, 0x22, 0xD3, 0xEE));
        _brushPink = SB(ColPink);
        _brushPinkSoft = SB(Color.FromArgb(0xCC, 0xFF, 0x2E, 0x88));
        _brushMint = SB(ColMint);

        _bandGradCyan = MakeLinear(new Point(0, 0), new Point(1, 0),
            (0.0, Color.FromArgb(0x00, 0x22, 0xD3, 0xEE)),
            (0.25, Color.FromArgb(0xCC, 0x22, 0xD3, 0xEE)),
            (0.5, Color.FromArgb(0xEE, 0xF5, 0xFF, 0xFF)),
            (0.78, Color.FromArgb(0xCC, 0xFF, 0x2E, 0x88)),
            (1.0, Color.FromArgb(0x00, 0xFF, 0x2E, 0x88)));
        _bandGradPink = MakeLinear(new Point(0, 0), new Point(1, 0),
            (0.0, Color.FromArgb(0x00, 0xFF, 0x2E, 0x88)),
            (0.3, Color.FromArgb(0xCC, 0xFF, 0x2E, 0x88)),
            (0.55, Color.FromArgb(0xEE, 0xFF, 0xFF, 0xFF)),
            (0.82, Color.FromArgb(0xCC, 0x8B, 0x5C, 0xF6)),
            (1.0, Color.FromArgb(0x00, 0x8B, 0x5C, 0xF6)));
        _beamGrad1 = MakeLinear(new Point(0, 0), new Point(1, 0),
            (0.0, Color.FromArgb(0x00, 0xFF, 0x2E, 0x88)),
            (0.45, Color.FromArgb(0x22, 0xFF, 0x2E, 0x88)),
            (0.55, Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            (0.72, Color.FromArgb(0x18, 0x22, 0xD3, 0xEE)),
            (1.0, Color.FromArgb(0x00, 0x22, 0xD3, 0xEE)));
        _beamGrad2 = MakeLinear(new Point(0, 0), new Point(1, 0),
            (0.0, Color.FromArgb(0x00, 0x8B, 0x5C, 0xF6)),
            (0.4, Color.FromArgb(0x20, 0x22, 0xD3, 0xEE)),
            (0.55, Color.FromArgb(0x30, 0xCF, 0xF8, 0xFF)),
            (0.75, Color.FromArgb(0x14, 0x8B, 0x5C, 0xF6)),
            (1.0, Color.FromArgb(0x00, 0x8B, 0x5C, 0xF6)));

        _flareWide = MakeLinear(new Point(0, 0), new Point(1, 0),
            (0.0, Color.FromArgb(0x00, 0x22, 0xD3, 0xEE)),
            (0.25, Color.FromArgb(0x38, 0x22, 0xD3, 0xEE)),
            (0.5, Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF)),
            (0.75, Color.FromArgb(0x38, 0xFF, 0x2E, 0x88)),
            (1.0, Color.FromArgb(0x00, 0xFF, 0x2E, 0x88)));
        _flareCore = MakeLinear(new Point(0, 0), new Point(1, 0),
            (0.0, Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF)),
            (0.3, Color.FromArgb(0xCC, 0xE0, 0xFB, 0xFF)),
            (0.5, Color.FromArgb(0xF5, 0xFF, 0xFF, 0xFF)),
            (0.7, Color.FromArgb(0xCC, 0xFF, 0xE0, 0xF4)),
            (1.0, Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF)));
        _vShaft = MakeHalo(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x55, 0x8F, 0xE0, 0xFF), Color.FromArgb(0x00, 0x22, 0xD3, 0xEE));

        _progressGrad = MakeLinear(new Point(0, 0), new Point(1, 0),
            (0.0, ColCyan), (0.45, ColViolet), (0.8, ColPink), (1.0, ColHot));

        _gridPen = FreezePen(SB(Color.FromArgb(0x3A, 0x22, 0xD3, 0xEE)), 1.35);
        _gridPenPink = FreezePen(SB(Color.FromArgb(0x2E, 0xFF, 0x2E, 0x88)), 1.2);
        _scanPen = FreezePen(SB(Color.FromArgb(0x26, 0x00, 0x00, 0x00)), 1.4);
        _hudPen = FreezePen(SB(Color.FromArgb(0x80, 0x8A, 0xE8, 0xFF)), 1.2);
        _hudPenPink = FreezePen(SB(Color.FromArgb(0x88, 0xFF, 0x5C, 0xA8)), 1.2);
        _cornerPen = FreezePen(SB(Color.FromArgb(0xB8, 0x9F, 0xE8, 0xFF)), 2.0);
        _bracketPen = FreezePen(SB(Color.FromArgb(0x60, 0x22, 0xD3, 0xEE)), 1.2);
        _rayPen = FreezePen(SB(Color.FromArgb(0xB0, 0xCF, 0xF0, 0xFF)), 1.6);
        _sparkGlowPen = FreezePen(SB(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)), 7.0);
        _sparkCorePen = FreezePen(SB(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF)), 2.4);
        _headPen = FreezePen(SB(Color.FromArgb(0x99, 0x67, 0xE8, 0xF9)), 3.2);
        _streakGlowPen = FreezePen(SB(Color.FromArgb(0x30, 0x67, 0xE8, 0xF9)), 10.0);
        _streakCorePen = FreezePen(SB(Color.FromArgb(0xDD, 0xF5, 0xFA, 0xFF)), 2.4);
        _retPen = FreezePen(SB(Color.FromArgb(0x7A, 0x8F, 0xE8, 0xFF)), 1.5);
        _retPenPink = FreezePen(SB(Color.FromArgb(0x70, 0xFF, 0x4D, 0x9A)), 1.3);
        _ringCorePen = FreezePen(SB(Color.FromArgb(0xF0, 0xF5, 0xFA, 0xFF)), 2.6);
        _ringGlowPen = FreezePen(SB(Color.FromArgb(0x66, 0xFF, 0x2E, 0x88)), 9.0);
        _ringEchoPen = FreezePen(SB(Color.FromArgb(0x88, 0xCF, 0xF0, 0xFF)), 1.6);
        _progressTrackPen = FreezePen(SB(Color.FromArgb(0xFF, 0x16, 0x24, 0x34)), 4.5);
        _quoteLinePen = FreezePen(SB(Color.FromArgb(0x66, 0x9F, 0xE8, 0xFF)), 1.4);
        _orbitTrailPen = FreezePen(SB(Color.FromArgb(0x55, 0x67, 0xE8, 0xF9)), 1.5);

        _wordGlowWide = FreezePen(SB(Color.FromArgb(0x30, 0x8B, 0x5C, 0xF6)), 26);
        _wordGlowPink = FreezePen(SB(Color.FromArgb(0x66, 0xFF, 0x2E, 0x88)), 14);
        _wordGlowCyan = FreezePen(SB(Color.FromArgb(0x58, 0x22, 0xD3, 0xEE)), 10);
        _quoteGlowCyan = FreezePen(SB(Color.FromArgb(0x30, 0x67, 0xE8, 0xF9)), 10);
        _quoteGlowPink = FreezePen(SB(Color.FromArgb(0x2A, 0xFF, 0x2E, 0x88)), 14);
        _titleGlowCyan = FreezePen(SB(Color.FromArgb(0x46, 0x22, 0xD3, 0xEE)), 20);
        _titleGlowPink = FreezePen(SB(Color.FromArgb(0x32, 0xFF, 0x2E, 0x88)), 28);
        _titleGhostCyan = FreezePen(SB(Color.FromArgb(0xCC, 0x22, 0xD3, 0xEE)), 4.2);
        _titleGhostPink = FreezePen(SB(Color.FromArgb(0xCC, 0xFF, 0x2E, 0x88)), 4.2);
        _sheenStrokePen = FreezePen(SB(Color.FromArgb(0xAA, 0x67, 0xE8, 0xF9)), 14);
        _sheenCorePen = FreezePen(SB(Color.FromArgb(0xEE, 0xF0, 0xFB, 0xFF)), 6.0);

        for (int i = 0; i < 3; i++)
        {
            Color c = i == 0 ? ColCyan : (i == 1 ? ColMint : ColHot);
            _tokenBrushes[i] = SB(Color.FromArgb(0xE0, c.R, c.G, c.B));
            _sparkBrushes[i] = SB(c);
            _sparkPens[i] = FreezePen(SB(Color.FromArgb(0xE0, c.R, c.G, c.B)), 2.6);
        }

        // ----- 文字/几何 -----
        _bootTitles[0] = BuildCenteredGeo("J1ah4o 0S", FaceTitle, 88, 548);
        _bootTitles[1] = BuildCenteredGeo("Ji4h4o 0S", FaceTitle, 88, 548);
        _bootTitles[2] = BuildCenteredGeo("Jiaha0 OS", FaceTitle, 88, 548);
        _bootTitles[3] = BuildCenteredGeo("Jiahao OS", FaceTitle, 88, 548);
        var titleBrush = MakeLinear(new Point(0, 0), new Point(1, 0),
            (0.0, ColWhite), (0.45, Color.FromRgb(0xCF, 0xF6, 0xFF)), (0.75, Color.FromRgb(0x67, 0xE8, 0xF9)),
            (0.92, Color.FromRgb(0xFF, 0x9E, 0xD6)), (1.0, ColWhite));
        _titleGrad = MakeLinearAbs(new Point(660, 548), new Point(1260, 548),
            (0.0, ColWhite), (0.45, Color.FromRgb(0xCF, 0xF6, 0xFF)), (0.75, Color.FromRgb(0x67, 0xE8, 0xF9)),
            (0.92, Color.FromRgb(0xFF, 0x9E, 0xD6)), (1.0, ColWhite));
        _ = titleBrush;

        var quoteFace = FaceQuote;
        _quoteGeo = BuildCenteredGeo("天冷加衣,寂寞加哥", quoteFace, 42, 932);
        _finaleQuoteGeo = BuildCenteredGeo("天冷加衣,寂寞加哥", quoteFace, 38, 908);
        _quoteGrad = MakeLinearAbs(new Point(690, 934), new Point(1230, 934),
            (0.0, Color.FromRgb(0x9F, 0xE8, 0xFF)), (0.35, ColWhite), (0.65, ColWhite), (1.0, Color.FromRgb(0xFF, 0xB8, 0xE0)));

        _subtitleFt = Ft("JIAOHAO OS   //   FULL-SCREEN CYBER TERMINAL   //   v2.1", FaceMonoBold, 19, SB(Color.FromArgb(0xDD, 0xB8, 0xD8, 0xEE)));
        _finalSubtitleFt = Ft("JIAOHAO OS   //   FULL-SCREEN CYBER TERMINAL   //   v2.1", FaceMonoBold, 19, SB(Color.FromArgb(0xDD, 0xB8, 0xD8, 0xEE)));
        _hudTl = Ft("JIAOHAO OS  //  CYBER STORM LOGO  //  v2.1", FaceMonoBold, 16, SB(Color.FromArgb(0xCC, 0x7C, 0x9F, 0xBC)));
        _hudBl = Ft("LOCAL ENGINE  ·  NO NETWORK  ·  5.10s @ 30FPS", FaceMono, 15, SB(Color.FromArgb(0xB0, 0x5E, 0x7C, 0x98)));
        _hudBr = Ft("CLICK / SPACE / ESC  TO SKIP", FaceMonoBold, 15, SB(Color.FromArgb(0xCC, 0x9F, 0xB8, 0xCE)));
        _finaleTag = Ft("C Y B E R   S T O R M   E D I T I O N", FaceMonoBold, 20, SB(Color.FromArgb(0xDD, 0xFF, 0x6E, 0xC8)));
        _bootLogFts = new FormattedText[_bootLogStrings.Length];
        for (int i = 0; i < _bootLogStrings.Length; i++)
            _bootLogFts[i] = Ft(_bootLogStrings[i], FaceMonoBold, 18, i == 2 ? SB(Color.FromArgb(0xF0, 0xFF, 0x6E, 0xC8)) : SB(Color.FromArgb(0xDE, 0x9F, 0xF0, 0xE4)));

        // ----- "JIA HAO" 艺术字几何 -----
        string[] letters = { "J", "I", "A", "H", "A", "O" };
        double[] gaps = { 0.045, 0.07, 0.33, 0.07, 0.08 };
        var fts = new FormattedText[letters.Length];
        double total = 0;
        for (int i = 0; i < letters.Length; i++)
        {
            fts[i] = Ft(letters[i], FaceBlack, WordFont, Brushes.White);
            total += fts[i].WidthIncludingTrailingWhitespace + (i < gaps.Length ? gaps[i] * WordFont : 0);
        }
        double italicLead = WordFont * 0.10;
        _wordLeft = HeroCx - total * 0.5 - italicLead;
        _wordRight = HeroCx + total * 0.5 + italicLead;
        _wordMidY = WordTop + WordFont * 0.52;
        _wordLetterGeos = new Geometry[letters.Length];
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };
        double x = _wordLeft + italicLead;
        for (int i = 0; i < letters.Length; i++)
        {
            var g = fts[i].BuildGeometry(new Point(x, WordTop));
            g.Freeze();
            _wordLetterGeos[i] = g;
            group.Children.Add(g);
            x += fts[i].WidthIncludingTrailingWhitespace + (i < gaps.Length ? gaps[i] * WordFont : 0);
        }
        group.Freeze();
        _wordGeo = group;
        _wordGrad = MakeLinearAbs(new Point(_wordLeft, 0), new Point(_wordRight, 0),
            (0.00, Color.FromRgb(0x67, 0xE8, 0xF9)),
            (0.24, Color.FromRgb(0x22, 0xD3, 0xEE)),
            (0.48, Color.FromRgb(0x7C, 0x8C, 0xFF)),
            (0.70, Color.FromRgb(0x8B, 0x5C, 0xF6)),
            (0.86, Color.FromRgb(0xFF, 0x2E, 0x88)),
            (1.00, Color.FromRgb(0xFF, 0xD1, 0xEC)));

        // ----- 扫描线 / 射线 / HUD 刻度环 -----
        var scan = new StreamGeometry();
        using (var c = scan.Open())
        {
            for (double y = 0; y <= DH; y += 4)
            {
                c.BeginFigure(new Point(0, y), false, false);
                c.LineTo(new Point(DW, y), true, false);
            }
        }
        scan.Freeze();
        _scanGeo = scan;

        _raysGeo = BuildRays(960, 360, 12, 140, 980, 0);
        _raysGeo2 = BuildRays(960, 392, 16, 240, 1040, 0.2);
        _bootReticleGeo = BuildTicks(960, BootLogoCY, 300, 64, 6, 20, 36);
        _heroReticleGeo1 = BuildTicks(HeroCx, HeroLogoCY, 330, 72, 5, 14, 30);
        _heroReticleGeo2 = BuildTicks(HeroCx, HeroLogoCY, 452, 48, 8, 10, 26);

        // ----- 颗粒噪点（两张交替闪烁） -----
        for (int g = 0; g < 2; g++) _grain[g] = BuildGrain(960, 540, 20261226 + g * 977);

        // ----- 池：代码字符 -----
        string[] pool =
        {
            "01", "10", "0x", "FF", "<>", "[]", "{}", "=>", "::", "&&", "//", "A7",
            "C:", "IO", "NTFS", "SYNC", "EXEC", "GL", "SCAN", "OS", "JIA", "HAO", "ERR", "v2.1",
            "RAM", "0F", "B8", "SYS"
        };
        for (int i = 0; i < pool.Length; i++)
            _tokens[i] = Ft(pool[i], FaceMonoBold, 18, _tokenBrushes[i % 3]);

        // ----- 粒子 -----
        var rng = _rng;
        for (int i = 0; i < _dust.Length; i++)
            _dust[i] = (rng.NextDouble() * DW, rng.NextDouble() * DH, 1.0 + rng.NextDouble() * 2.4, rng.NextDouble() * Math.PI * 2, 0.8 + rng.NextDouble() * 2.2, rng.Next(3));
        for (int i = 0; i < _streaks.Length; i++)
            _streaks[i] = new StreakFx
            {
                Angle = rng.NextDouble() * Math.PI * 2,
                R0 = 920 + rng.NextDouble() * 520,
                R1 = 170 + rng.NextDouble() * 160,
                Phase = rng.NextDouble() * 2.2,
                Dur = 0.42 + rng.NextDouble() * 0.36,
                Trail = 120 + rng.NextDouble() * 190,
                Swirl = (rng.NextDouble() * 2 - 1) * 0.55,
                Bucket = rng.Next(3)
            };
        for (int i = 0; i < _orbit.Length; i++)
        {
            double dir = rng.NextDouble() < 0.5 ? -1 : 1;
            _orbit[i] = new OrbitTok
            {
                Tok = rng.Next(_tokens.Length),
                A0 = rng.NextDouble() * Math.PI * 2,
                R = HeroL * (0.92 + rng.NextDouble() * 0.78),
                Omega = dir * (0.26 + rng.NextDouble() * 0.5),
                Phase = rng.NextDouble() * Math.PI * 2,
                Alpha = 0.42 + rng.NextDouble() * 0.35
            };
        }
        for (int i = 0; i < _converge.Length; i++)
            _converge[i] = new ConvergeTok
            {
                Tok = rng.Next(_tokens.Length),
                Angle = rng.NextDouble() * Math.PI * 2,
                R0 = 560 + rng.NextDouble() * 420,
                R1 = HeroL * (0.52 + rng.NextDouble() * 0.14),
                Delay = 2.95 + rng.NextDouble() * 0.95,
                Dur = 0.55 + rng.NextDouble() * 0.36,
                Swirl = (rng.NextDouble() * 2 - 1) * 0.9
            };
        for (int i = 0; i < _edgeTok.Length; i++)
            _edgeTok[i] = (i * Math.PI * 2 / 3, 0.42 + i * 0.18, rng.NextDouble() * 6, i);

        // 冲击火花：按节拍爆发
        double[] triggers = { 0.0, 0.58, 1.16, 1.74, 2.32, 2.90, 3.48, 4.06, 4.64, 5.22, 5.80, 6.38, 6.96, 7.54 };
        int[] counts = { 18, 10, 10, 22, 14, 30, 12, 38, 12, 34, 28, 14, 42, 48 };
        var sparks = new List<SparkFx>();
        for (int bi = 0; bi < triggers.Length; bi++)
        {
            for (int i = 0; i < counts[bi]; i++)
            {
                bool finale = triggers[bi] >= 7.5;
                sparks.Add(new SparkFx
                {
                    Trigger = triggers[bi] + rng.NextDouble() * 0.03,
                    Angle = rng.NextDouble() * Math.PI * 2,
                    Dist = 220 + rng.NextDouble() * (finale ? 640 : 460),
                    Len = 46 + rng.NextDouble() * 120,
                    Life = 0.28 + rng.NextDouble() * 0.32,
                    Bucket = rng.Next(3),
                    CY = triggers[bi] < 2.9 ? BootLogoCY : (finale ? 392 : HeroLogoCY)
                });
            }
        }
        _sparks = sparks.ToArray();

        // 进度条相关隐藏实例避免未使用警告（titleBrush 仅占位）
        _ = _quoteGlowPink;
    }

    // =====================================================================
    //  主入口
    // =====================================================================
    public void DrawFrame(DrawingContext dc, double t)
    {
        dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, _pxW, _pxH));
        dc.PushTransform(new ScaleTransform(_s, _s));
        if (t < PhaseCut) DrawBoot(dc, t);
        else DrawLogo(dc, t);
        DrawGlobalFx(dc, t);
        dc.Pop();
    }

    // =====================================================================
    //  第一段：赛博故障启动页（0.00–2.90s）
    // =====================================================================
    private void DrawBoot(DrawingContext dc, double t)
    {
        double kick = Pulse(t, 0.58, 0.09) + Pulse(t, 1.16, 0.06) + Pulse(t, 1.74, 0.08) + Pulse(t, 2.32, 0.08);
        double preCut = EaseIn(Clamp01((t - 2.70) / 0.20));
        double zoom = 1.055 - 0.055 * EaseOut(t / 0.9) + 0.018 * Pulse(t, 0.58, 0.10) + 0.024 * Pulse(t, 1.74, 0.09) + 0.032 * Pulse(t, 2.32, 0.08) + 0.075 * preCut;
        double shake = (3.0 * Pulse(t, 1.16, 0.05) + 4.5 * Pulse(t, 1.74, 0.055) + 5.5 * Pulse(t, 2.32, 0.06) + 10.0 * preCut) * Math.Max(0.25, t / 0.2);
        double g = GlitchAt(t) + 0.55 * preCut;
        int seed = (int)Math.Round(t * 30);

        dc.PushTransform(new MatrixTransform(Camera(zoom, shake, t)));

        DrawBackdrop(dc, t, 0);
        DrawFloorGrid(dc, t, 690, 0.34 + 0.18 * kick + 0.4 * preCut);
        DrawDiagonalBands(dc, t, 0.55);

        // 旋转 HUD 刻度环 + 外环
        double retA = EaseOut((t - 0.05) / 0.45) * (0.55 + 0.2 * kick) * (1.0 - 0.4 * preCut);
        if (retA > 0.01)
        {
            dc.PushOpacity(retA);
            dc.PushTransform(new RotateTransform(t * 14.0, BootCx, BootLogoCY));
            dc.DrawGeometry(null, _retPen, _bootReticleGeo);
            dc.DrawEllipse(null, _retPen, new Point(BootCx, BootLogoCY), 300, 300);
            dc.Pop();
            dc.Pop();
            dc.PushOpacity(retA * 0.5);
            dc.PushTransform(new RotateTransform(-t * 9.0, BootCx, BootLogoCY));
            dc.DrawEllipse(null, _retPenPink, new Point(BootCx, BootLogoCY), 388, 388);
            dc.Pop();
            dc.Pop();
        }

        // 中心光晕 / 能量爆发
        dc.PushOpacity(0.55 + 0.35 * Pulse(t, 0.0, 0.10) + 0.25 * kick);
        dc.DrawEllipse(_bloomCyan, null, new Point(BootCx, BootLogoCY), 520, 460);
        dc.DrawEllipse(_bloomPink, null, new Point(BootCx + 190, BootLogoCY + 120), 430, 380);
        dc.Pop();

        // 星尘 / 冲击流光
        DrawDust(dc, t, 0.72);
        DrawStreaks(dc, t, BootCx, BootLogoCY, 0.45 + 0.45 * kick + 0.5 * preCut, 2.6, 0.9);
        DrawSparks(dc, t);

        // Logo：0.12–0.56 快速逐笔绘制 + 节拍弹出/故障
        double pop = 1.0 + 0.055 * Pulse(t, 0.58, 0.09) + 0.038 * Pulse(t, 1.16, 0.07) + 0.055 * Pulse(t, 1.74, 0.085) + 0.07 * Pulse(t, 2.32, 0.08) + 0.11 * preCut;
        double logoGlitch = 0.22 + 0.6 * Pulse(t, 0.0, 0.07) + 0.55 * Pulse(t, 1.16, 0.07) + 0.55 * Pulse(t, 1.74, 0.06) + 0.65 * Pulse(t, 2.32, 0.07) + 0.55 * preCut;
        if (Hash(seed, 31) < 0.10 + 0.4 * preCut) logoGlitch += 0.35;
        DrawLogoRig(dc, _bootLogo, t, 0.12, 0.42, pop, logoGlitch, seed, 1.0);

        // 标题（解码故障 + 渐变 + RGB 残影）
        DrawBootTitle(dc, t, g, seed);

        // 启动日志（左侧）
        for (int i = 0; i < _bootLogFts.Length; i++)
        {
            double lt = t - _bootLogTimes[i];
            if (lt <= 0) continue;
            double a = Clamp01(lt / 0.12);
            double jit = lt < 0.16 ? (Hash(seed + i, 5) * 2 - 1) * 8 : 0;
            dc.PushOpacity(a);
            dc.DrawText(_bootLogFts[i], new Point(92 + jit, 122 + i * 32));
            dc.Pop();
        }
        // 左侧竖线装饰
        dc.PushOpacity(EaseOut(t / 0.5) * 0.7);
        dc.DrawLine(_hudPen, new Point(72, 110), new Point(72, 270));
        for (int i = 0; i < 5; i++)
            dc.DrawLine(_hudPenPink, new Point(64, 122 + _bootLogTimes[i] * 0 + i * 32 + 8), new Point(72, 122 + i * 32 + 8));
        dc.Pop();

        // 右侧遥测条
        dc.PushOpacity(EaseOut((t - 0.2) / 0.4) * 0.8);
        for (int i = 0; i < 12; i++)
        {
            double h = 14 + 44 * (0.5 + 0.5 * Math.Sin(t * (5.0 + i * 1.3) + i * 1.7));
            var c = i % 3 == 0 ? _brushPinkSoft : _brushCyanSoft;
            dc.DrawRectangle(c, null, new Rect(1762 + i * 12, 360 - h, 5, h));
        }
        dc.DrawLine(_hudPen, new Point(1756, 362), new Point(1902, 362));
        dc.Pop();

        // 进度条
        DrawBootProgress(dc, t, preCut, seed);

        // 底部大字（1.74s 随节拍故障显形）
        DrawBootQuote(dc, t, g, seed);

        dc.Pop(); // 相机

        // HUD 角标 / 顶底信息
        DrawHudFrame(dc, t, 0.85);
        dc.PushOpacity(EaseOut((t - 0.6) / 0.5) * 0.85);
        dc.DrawText(_hudBr, new Point(DW - 52 - _hudBr.Width, DH - 54));
        dc.Pop();

        // 直角切割能量线
        DrawCornerSlashes(dc, t, 0.55 + 0.35 * kick);
    }

    private void DrawBootTitle(DrawingContext dc, double t, double g, int seed)
    {
        double appear = Clamp01((t - 0.50) / 0.16);
        if (appear <= 0.01) return;
        int variant = t < 0.64 ? 0 : (t < 0.78 ? 1 : (t < 0.94 ? 2 : 3));
        var geo = _bootTitles[variant];
        double pop = 1.0 + 0.06 * Pulse(t, 1.16, 0.07) + 0.045 * Pulse(t, 1.74, 0.07) + 0.06 * Pulse(t, 2.32, 0.075);
        double yoff = (1 - EaseOut(appear)) * 16;
        double dx = (4 + 20 * Math.Min(1.2, g)) * (t < 1.02 ? 1.5 : 1);

        dc.PushOpacity(appear);
        dc.PushTransform(new TranslateTransform(0, yoff));
        dc.PushTransform(new ScaleTransform(pop, pop, 960, 604));

        // 发光层
        dc.PushOpacity(0.75 + 0.25 * Math.Sin(t * 8.0));
        dc.DrawGeometry(null, _titleGlowPink, geo);
        dc.DrawGeometry(null, _titleGlowCyan, geo);
        dc.Pop();
        // RGB 残影
        if (g > 0.12)
        {
            dc.PushOpacity(Math.Min(0.9, 0.55 * g + 0.22));
            dc.PushTransform(new TranslateTransform(-dx, 0));
            dc.DrawGeometry(null, _titleGhostCyan, geo);
            dc.Pop();
            dc.PushTransform(new TranslateTransform(dx, 0));
            dc.DrawGeometry(null, _titleGhostPink, geo);
            dc.Pop();
            dc.Pop();
        }
        dc.DrawGeometry(_titleGrad, null, geo);

        // 故障切片重影
        if (g > 0.3)
        {
            int bands = 2 + (int)(Math.Min(1.0, g) * 4);
            for (int k = 0; k < bands; k++)
            {
                double y = 540 + Hash(k * 7 + seed, 3) * 140;
                double bh = 5 + Hash(k * 5 + seed, 11) * 26;
                double shift = (Hash(k * 3 + seed, 17) * 2 - 1) * (18 + 60 * g);
                dc.PushClip(new RectangleGeometry(new Rect(0, y, DW, bh)));
                dc.PushTransform(new TranslateTransform(shift, 0));
                dc.DrawGeometry(k % 2 == 0 ? _brushCyanSoft : _brushWhiteSoft, null, geo);
                dc.Pop();
                dc.Pop();
            }
        }
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    private void DrawBootProgress(DrawingContext dc, double t, double preCut, int seed)
    {
        double fade = EaseOut((t - 0.08) / 0.4);
        if (fade <= 0.01) return;
        double p = EaseInOut(Clamp01((t - 0.18) / (2.76 - 0.18)));
        int pct = (int)Math.Round(p * 100);
        double jitter = preCut > 0 ? (Hash(seed, 23) * 2 - 1) * 12 * preCut : (Hash(seed, 23) < 0.12 ? (Hash(seed, 29) * 2 - 1) * 4 : 0);
        double barX = 730 + jitter, barW = 460, barY = 786;

        dc.PushOpacity(fade);
        var label = Ft(preCut > 0.3 ? $"!! KERNEL OVERDRIVE  ·  {pct:D2}%  !!" : $"INITIALIZING SYSTEM  ·  {pct:D2}%",
            FaceMonoBold, 18, preCut > 0.3 ? _brushPinkSoft : _brushCyanSoft);
        dc.DrawText(label, new Point(960 - label.Width / 2, 746));

        dc.DrawLine(_progressTrackPen, new Point(barX, barY), new Point(barX + barW, barY));
        double fw = barW * p;
        if (fw > 1)
        {
            dc.DrawRoundedRectangle(_progressGrad, null, new Rect(barX, barY - 2.2, fw, 4.4), 2, 2);
            dc.PushOpacity(0.9);
            dc.DrawRectangle(_brushCyanSoft, null, new Rect(barX + fw - 2, barY - 7, 4, 14));
            dc.Pop();
            dc.DrawEllipse(_flashRadial, null, new Point(barX + fw, barY), 15, 15);
        }
        // 分段刻度（故障撕裂感）
        for (double sx = barX + 24; sx < barX + barW; sx += 24)
        {
            double tear = preCut > 0 ? Hash((int)sx + seed, 9) * 5 * preCut : 0;
            dc.DrawLine(_progressTrackPen, new Point(sx, barY - 5 - tear), new Point(sx, barY + 5 - tear));
        }
        // 边缘细刻度
        for (int i = 0; i <= 10; i++)
        {
            double tx = barX + barW * i / 10.0;
            dc.DrawLine(_hudPen, new Point(tx, barY + 16), new Point(tx, barY + 20 + (i % 5 == 0 ? 4 : 0)));
        }
        dc.Pop();
    }

    private void DrawBootQuote(DrawingContext dc, double t, double g, int seed)
    {
        double q = Clamp01((t - 1.74) / 0.34);
        if (q <= 0.005) return;
        double e = EaseOut(q);
        double jitter = q < 0.35 ? (Hash(seed, 41) * 2 - 1) * 10 * (1 - q / 0.35) : 0;
        double yoff = (1 - e) * 16;
        double midY = 936;

        dc.PushOpacity(Clamp01(q * 3.5));
        dc.PushTransform(new TranslateTransform(jitter, yoff));
        dc.DrawGeometry(null, _quoteGlowPink, _quoteGeo);
        dc.DrawGeometry(null, _quoteGlowCyan, _quoteGeo);
        if (g > 0.15)
        {
            double dx = 5 + 20 * Math.Min(1.2, g);
            dc.PushOpacity(0.55);
            dc.PushTransform(new TranslateTransform(-dx, 0));
            dc.DrawGeometry(_brushCyanSoft, null, _quoteGeo);
            dc.Pop();
            dc.PushTransform(new TranslateTransform(dx, 0));
            dc.DrawGeometry(_brushPinkSoft, null, _quoteGeo);
            dc.Pop();
            dc.Pop();
        }
        dc.DrawGeometry(_quoteGrad, null, _quoteGeo);
        dc.Pop();
        dc.Pop();

        // 两侧渐隐细线
        double lineY = midY - 2;
        double expand = e * 84;
        double leftEdge = 960 - 280 - (1 - e) * 20;
        double rightEdge = 960 + 280 + (1 - e) * 20;
        dc.PushOpacity(0.72 * Clamp01(q * 2));
        dc.DrawLine(_quoteLinePen, new Point(leftEdge - expand, lineY), new Point(leftEdge, lineY));
        dc.DrawLine(_quoteLinePen, new Point(rightEdge, lineY), new Point(rightEdge + expand, lineY));
        dc.DrawEllipse(_brushCyanSoft, null, new Point(leftEdge - expand, lineY), 2.2, 2.2);
        dc.DrawEllipse(_brushPinkSoft, null, new Point(rightEdge + expand, lineY), 2.2, 2.2);
        dc.Pop();
    }

    // =====================================================================
    //  第二段：赛博霓虹 Logo 风暴（2.90–6.96s）+ 终章定格（6.96–8.00s）
    // =====================================================================
    private void DrawLogo(DrawingContext dc, double t)
    {
        double lockP = Pulse(t, 4.06, 0.095);
        double slamP = Pulse(t, 5.22, 0.075);
        double stormP = Pulse(t, 5.80, 0.075);
        double cutP = Pulse(t, 6.96, 0.09);
        double hitP = Pulse(t, 7.54, 0.075);
        double finale = Clamp01((t - FinaleAt) / 0.45);

        double zoom = 1.035 - 0.035 * EaseOut(Clamp01((t - PhaseCut) / 0.55));
        zoom += 0.042 * lockP + 0.03 * slamP + 0.022 * stormP + 0.055 * cutP + 0.045 * hitP;
        zoom += 0.028 * EaseOut(finale) + 0.018 * Clamp01((t - 7.54) / 0.46);
        double shake = (5.0 * lockP + 4.2 * slamP + 3.2 * stormP + 8.0 * cutP + 6.0 * hitP) * Math.Max(0.3, Math.Min(1, (t - PhaseCut) / 0.25));
        if (t > 7.62) shake += 2.2 * (1 - Clamp01((t - 7.62) / 0.32)) * Math.Sin(t * 190);
        double g = GlitchAt(t);
        int seed = (int)Math.Round(t * 30);

        dc.PushTransform(new MatrixTransform(Camera(zoom, shake, t)));

        DrawBackdrop(dc, t, 1);
        DrawLogoReticle(dc, t, lockP, slamP, cutP, hitP);
        DrawFloorGrid(dc, t, 742, 0.22 + 0.1 * lockP + 0.12 * slamP + 0.18 * hitP);
        DrawDiagonalBands(dc, t, 0.72 + 0.18 * finale);
        DrawVortexRays(dc, t, lockP + slamP + cutP + hitP, 0.8 + 0.2 * finale);

        dc.PushOpacity(0.65 + 0.25 * lockP + 0.2 * slamP + 0.25 * hitP);
        dc.DrawEllipse(_bloomCyan, null, new Point(960, 390), 560, 480);
        dc.DrawEllipse(_bloomPink, null, new Point(960, 520), 680, 420);
        dc.DrawEllipse(_bloomViolet, null, new Point(960, 420), 760, 540);
        dc.Pop();

        DrawDust(dc, t, 0.85 + 0.2 * finale);
        DrawStreaks(dc, t, 960, 398, 0.55 + 0.6 * (lockP + cutP + hitP), 2.2, 1.0);
        DrawConverge(dc, t);

        // 背景旋转刻度环（位于 Logo 后方）
        double retA = EaseOut((t - 3.05) / 0.7) * (0.62 + 0.22 * (lockP + slamP));
        if (retA > 0.01)
        {
            dc.PushOpacity(retA);
            dc.PushTransform(new RotateTransform(t * 10.0, 960, 398));
            dc.DrawGeometry(null, _retPen, _heroReticleGeo1);
            dc.Pop();
            dc.Pop();
            dc.PushOpacity(retA * 0.55);
            dc.PushTransform(new RotateTransform(-t * 6.0, 960, 398));
            dc.DrawGeometry(null, _retPenPink, _heroReticleGeo2);
            dc.Pop();
            dc.Pop();
        }

        // 核心 Logo：2.96–3.94 逐笔绘制；4.06 锁定后完整爆发
        if (t < 4.06)
        {
            double popDraw = 1.0 + 0.03 * Pulse(t, 3.48, 0.07) + 0.02 * EaseOut(Clamp01((t - 3.85) / 0.2));
            DrawLogoRig(dc, _heroLogo, t, 2.96, 1.02, popDraw, Math.Max(0.16, g), seed, 1.0);
        }
        else
        {
            double pop = 1.0 + 0.07 * lockP + 0.04 * slamP + 0.03 * stormP + 0.06 * cutP + 0.05 * hitP + 0.006 * Math.Sin(t * 6.2);
            double glow = 1.0 + 0.55 * lockP + 0.3 * slamP + 0.25 * stormP + 0.45 * cutP + 0.5 * hitP;
            DrawLogoStable(dc, _heroLogo, t, pop, glow, g, seed);
            DrawShock(dc, t, 4.06, 0.48, 400, 1.0, 36);
            DrawShock(dc, t, 5.22, 0.46, 440, 0.9, 28);
            DrawShock(dc, t, 5.80, 0.40, 380, 0.55, 18);
            DrawShock(dc, t, 6.96, 0.50, 470, 1.0, 40);
            DrawShock(dc, t, 7.54, 0.52, 520, 1.0, 48);
            DrawScanRing(dc, t);
            DrawVerticalShaft(dc, t, lockP + 0.7 * slamP + 0.5 * cutP + 0.85 * hitP);
        }

        // 光轴耀斑
        DrawFlare(dc, t, lockP, slamP, cutP, hitP);

        // 代码轨道粒子 / 火花
        DrawOrbit(dc, t);
        DrawSparks(dc, t);

        // 字标「JIA HAO」与装饰
        DrawWordmark(dc, t, g, seed, slamP, cutP, hitP);

        dc.Pop(); // 相机

        DrawHudFrame(dc, t, 0.95);
        dc.PushOpacity(EaseOut((t - 4.6) / 0.5) * 0.85);
        dc.DrawText(_hudBr, new Point(DW - 52 - _hudBr.Width, DH - 54));
        dc.Pop();
        DrawCornerSlashes(dc, t, 0.6 + 0.3 * (lockP + hitP));
    }

    private void DrawLogoReticle(DrawingContext dc, double t, double lockP, double slamP, double cutP, double hitP)
    {
        // 中心锁定环（4.06 扫出后保持反向缓慢旋转）
        if (t >= 4.06)
        {
            double e = EaseOut(Clamp01((t - 4.06) / 0.58));
            double sweep = 330 * e;
            double a1 = (-90 + (t - 4.64) * 26) * Math.PI / 180;
            double R = 236;
            var p1 = new Point(960 + R * Math.Cos(a1), 398 + R * Math.Sin(a1));
            var p2 = new Point(960 + R * Math.Cos(a1 + sweep * Math.PI / 180), 398 + R * Math.Sin(a1 + sweep * Math.PI / 180));
            var geo = new StreamGeometry();
            using (var c = geo.Open())
            {
                c.BeginFigure(p1, false, false);
                c.ArcTo(p2, new Size(R, R), 0, sweep > 180, SweepDirection.Clockwise, true, true);
            }
            geo.Freeze();
            dc.PushOpacity(0.85);
            dc.DrawGeometry(null, _ringGlowPen, geo);
            dc.DrawGeometry(null, _ringCorePen, geo);
            dc.Pop();
            // 卫星光点
            for (int i = 0; i < 3; i++)
            {
                double ang = (t - 4.06) * 1.5 + i * Math.PI * 2 / 3;
                var pt = new Point(960 + R * Math.Cos(ang), 398 + R * Math.Sin(ang));
                dc.PushOpacity(0.9);
                dc.DrawEllipse(_sparkBrushes[i], null, pt, 4.2, 4.2);
                dc.DrawEllipse(_flashRadial, null, pt, 12, 12);
                dc.Pop();
            }
        }
    }

    private void DrawLogoStable(DrawingContext dc, LogoRig rig, double t, double pop, double glow, double g, int seed)
    {
        dc.PushTransform(new ScaleTransform(pop, pop, rig.Cx, rig.Cy));
        dc.PushOpacity(Math.Min(1, 0.55 * glow));
        dc.DrawGeometry(null, rig.GlowWidePen, rig.FullGeo);
        dc.DrawGeometry(null, rig.GlowPinkPen, rig.FullGeo);
        dc.DrawGeometry(null, rig.GlowCyanPen, rig.FullGeo);
        dc.Pop();

        double edge = 0.55 * Pulse(t, 4.06, 0.13) + 0.42 * Pulse(t, 5.22, 0.1) + 0.55 * Pulse(t, 6.96, 0.11) + 0.6 * Pulse(t, 7.54, 0.1) + 0.16;
        if (edge > 0.03)
        {
            dc.PushOpacity(Math.Min(1, edge));
            dc.DrawGeometry(null, rig.NeonEdgePen, rig.FullGeo);
            dc.Pop();
        }

        // RGB 色散残影
        if (g > 0.12)
        {
            double dx = 5 + 30 * Math.Min(1.25, g);
            dc.PushOpacity(Math.Min(0.95, 0.35 + 0.55 * g));
            dc.PushTransform(new TranslateTransform(-dx, 0));
            dc.DrawGeometry(null, rig.GhostCyanPen, rig.FullGeo);
            dc.Pop();
            dc.PushTransform(new TranslateTransform(dx, 0));
            dc.DrawGeometry(null, rig.GhostPinkPen, rig.FullGeo);
            dc.Pop();
            dc.Pop();
        }

        dc.DrawGeometry(null, rig.CorePen, rig.FullGeo);
        dc.DrawGeometry(null, rig.HotPen, rig.FullGeo);

        // 故障切片复制
        if (g > 0.25)
        {
            int bands = 3 + (int)(Math.Min(1.0, g) * 5);
            for (int k = 0; k < bands; k++)
            {
                double u = Hash(k * 7 + seed, 3);
                double y = rig.Cy - rig.L * 0.58 + u * rig.L * 1.16;
                double bh = 4 + Hash(k * 5 + seed, 11) * 34 * (0.6 + g);
                double shift = (Hash(k * 3 + seed, 17) * 2 - 1) * (24 + 110 * g);
                dc.PushClip(new RectangleGeometry(new Rect(0, y, DW, bh)));
                dc.PushTransform(new TranslateTransform(shift, 0));
                dc.PushOpacity(Math.Min(1, 0.55 + 0.45 * g));
                dc.DrawGeometry(null, k % 3 == 0 ? rig.GhostCyanPen : (k % 3 == 1 ? rig.GlitchWhitePen : rig.GhostPinkPen), rig.FullGeo);
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }
        }
        dc.Pop();
    }

    private void DrawLogoRig(DrawingContext dc, LogoRig rig, double t, double start, double totalDur, double pop, double glitch, int seed, double glowMul)
    {
        // 计算各笔画时间
        double totalLen = 0;
        for (int i = 0; i < rig.Cum.Length; i++) totalLen += rig.Cum[i];
        double cursor = start;
        bool allDone = true;
        dc.PushTransform(new ScaleTransform(pop, pop, rig.Cx, rig.Cy));

        double gDx = glitch > 0.25 ? (4 + 20 * Math.Min(1.2, glitch)) : 0;

        for (int i = 0; i < rig.Pts.Length; i++)
        {
            double dur = Math.Max(0.17, rig.Cum[i] / totalLen * totalDur);
            double local = (t - cursor) / dur;
            double next = cursor + dur * 0.93;
            if (local <= 0) { allDone = false; cursor = next; continue; }
            if (local < 1) allDone = false;
            double p = Clamp01(local);
            double dist = EaseInOut(p) * rig.Cum[i];

            if (p >= 1)
            {
                var full = rig.FullStrokeGeo[i];
                DrawStrokeLayers(dc, rig, full, glowMul, 1.0, t, glitch, gDx);
            }
            else
            {
                var geo = rig.Partial(i, 0, dist);
                DrawStrokeLayers(dc, rig, geo, glowMul, 1.0, t, glitch * 0.7, gDx);
                // 拖尾 + 笔尖
                double from = Math.Max(0, dist - Math.Min(190, rig.Cum[i] * 0.42));
                var trail = rig.Partial(i, from, dist);
                dc.DrawGeometry(null, rig.TrailPen, trail);
                var head = rig.PointAt(i, dist);
                dc.DrawEllipse(rig.HeadHalo, null, head, rig.Sw * 2.6, rig.Sw * 2.6);
                dc.DrawEllipse(_brushWhite, null, head, rig.Sw * 0.55, rig.Sw * 0.55);
            }
            cursor = next;
        }

        // 完成后 RGB 残影 + 切片
        if (allDone && t >= start + totalDur * 0.86 && glitch > 0.25)
        {
            if (gDx > 0)
            {
                dc.PushOpacity(Math.Min(0.9, 0.35 + 0.45 * glitch));
                dc.PushTransform(new TranslateTransform(-gDx, 0));
                dc.DrawGeometry(null, rig.GhostCyanPen, rig.FullGeo);
                dc.Pop();
                dc.PushTransform(new TranslateTransform(gDx, 0));
                dc.DrawGeometry(null, rig.GhostPinkPen, rig.FullGeo);
                dc.Pop();
                dc.Pop();
            }
            int bands = 2 + (int)(Math.Min(1.0, glitch) * 4);
            for (int k = 0; k < bands; k++)
            {
                double y = rig.Cy - rig.L * 0.6 + Hash(k * 9 + seed, 7) * rig.L * 1.2;
                double bh = 4 + Hash(k * 5 + seed, 13) * 26 * (0.5 + glitch);
                double shift = (Hash(k * 3 + seed, 19) * 2 - 1) * (18 + 70 * glitch);
                dc.PushClip(new RectangleGeometry(new Rect(0, y, DW, bh)));
                dc.PushTransform(new TranslateTransform(shift, 0));
                dc.PushOpacity(Math.Min(0.95, 0.5 + 0.4 * glitch));
                dc.DrawGeometry(null, k % 2 == 0 ? rig.GlitchWhitePen : rig.GhostCyanPen, rig.FullGeo);
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }
        }
        dc.Pop();
    }

    private void DrawStrokeLayers(DrawingContext dc, LogoRig rig, Geometry geo, double glowMul, double alpha, double t, double glitch, double gDx)
    {
        dc.PushOpacity(Math.Min(1, 0.55 * glowMul));
        dc.DrawGeometry(null, rig.GlowWidePen, geo);
        dc.DrawGeometry(null, rig.GlowPinkPen, geo);
        dc.DrawGeometry(null, rig.GlowCyanPen, geo);
        dc.Pop();
        if (glitch > 0.3 && gDx > 0)
        {
            dc.PushOpacity(Math.Min(0.85, 0.35 + 0.4 * glitch));
            dc.PushTransform(new TranslateTransform(-gDx * 0.8, 0));
            dc.DrawGeometry(null, rig.GhostCyanPen, geo);
            dc.Pop();
            dc.PushTransform(new TranslateTransform(gDx * 0.8, 0));
            dc.DrawGeometry(null, rig.GhostPinkPen, geo);
            dc.Pop();
            dc.Pop();
        }
        dc.DrawGeometry(null, rig.CorePen, geo);
        dc.DrawGeometry(null, rig.HotPen, geo);
    }

    private void DrawWordmark(DrawingContext dc, double t, double g, int seed, double slamP, double cutP, double hitP)
    {
        double first = 4.66;
        const double dur = 0.32, stagger = 0.058;
        bool any = false;

        // 字标底部落地辉光
        double floorIn = EaseOut((t - 4.70) / 0.38);
        if (floorIn > 0.01)
        {
            double pul = 0.6 + 0.4 * Math.Sin(t * 5.2);
            dc.PushOpacity(floorIn * (0.4 + 0.35 * pul) * (1 - 0.45 * EaseIn(Clamp01((t - 7.76) / 0.22))));
            dc.DrawEllipse(_bloomPink, null, new Point(960, 790), 430, 62);
            dc.DrawEllipse(_bloomCyan, null, new Point(960, 788), 300, 40);
            dc.Pop();
        }

        for (int i = 0; i < _wordLetterGeos.Length; i++)
        {
            double local = (t - (first + i * stagger)) / dur;
            if (local <= 0) continue;
            any = true;
            var geo = _wordLetterGeos[i];
            double p = Clamp01(local);
            bool landed = p >= 1.0;
            double eased = landed ? 1.0 : EaseOut(local);
            double alpha = landed ? 1.0 : Clamp01(p * 5.0);
            double yoff = landed ? 0.0 : (1 - eased) * WordFont * 0.20;
            double slam = landed ? 1.0 : 0.52 + 0.48 * BackOut(p);

            bool pushA = alpha < 0.999;
            if (pushA) dc.PushOpacity(alpha);
            bool pushY = yoff > 0.05;
            if (pushY) dc.PushTransform(new TranslateTransform(0, yoff));
            bool pushS = Math.Abs(slam - 1) > 0.0006;
            if (pushS) dc.PushTransform(new ScaleTransform(slam, slam, 960, _wordMidY));

            if (!landed && p < 0.8)
            {
                double sp = WordFont * 0.10 * (1 - eased);
                if (sp > 0.4)
                {
                    dc.PushOpacity(0.7 * (1 - p / 0.8));
                    dc.PushTransform(new TranslateTransform(-sp, 0));
                    dc.DrawGeometry(null, _titleGhostCyan, geo);
                    dc.Pop();
                    dc.PushTransform(new TranslateTransform(sp, 0));
                    dc.DrawGeometry(null, _titleGhostPink, geo);
                    dc.Pop();
                    dc.Pop();
                }
            }

            dc.DrawGeometry(null, _wordGlowWide, geo);
            dc.DrawGeometry(null, _wordGlowPink, geo);
            dc.DrawGeometry(_wordGrad, null, geo);

            if (!landed && p > 0.05 && p < 0.95)
            {
                double hit = Math.Exp(-Math.Pow((p - 0.58) / 0.15, 2));
                if (hit > 0.03)
                {
                    dc.PushOpacity(hit * 0.82);
                    dc.DrawGeometry(_brushWhite, null, geo);
                    dc.Pop();
                }
            }
            if (pushS) dc.Pop();
            if (pushY) dc.Pop();
            if (pushA) dc.Pop();
        }

        if (!any) return;

        // 字标合成后的故障切片
        if (g > 0.22)
        {
            int bands = 2 + (int)(Math.Min(1.0, g) * 4);
            for (int k = 0; k < bands; k++)
            {
                double y = WordTop - 16 + Hash(k * 7 + seed, 43) * (WordFont * 1.22);
                double bh = 4 + Hash(k * 5 + seed, 47) * 22 * (0.5 + g);
                double shift = (Hash(k * 3 + seed, 53) * 2 - 1) * (16 + 64 * g);
                dc.PushClip(new RectangleGeometry(new Rect(0, y, DW, bh)));
                dc.PushTransform(new TranslateTransform(shift, 0));
                dc.PushOpacity(Math.Min(0.92, 0.45 + 0.4 * g));
                dc.DrawGeometry(k % 3 == 0 ? _brushCyanSoft : (k % 3 == 1 ? _brushWhiteSoft : _brushPinkSoft), null, _wordGeo);
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }
        }

        // 三次扫光：粉（5.22）/ 冷青（5.90）/ 终章白（7.54）
        DrawWordSheen(dc, t, 5.22, 0.52, _brushWhiteSoft, 0.92, false);
        DrawWordSheen(dc, t, 5.92, 0.48, _brushCyanSoft, 0.8, true);
        DrawWordSheen(dc, t, 7.54, 0.42, _brushWhiteSoft, 0.95, false);

        // 字标下方斜切能量线
        double lp = (t - (first + 0.2)) / 0.32;
        if (lp > 0 && lp < 1)
        {
            double hw = (_wordRight - _wordLeft) * 0.48 * EaseOut(lp);
            dc.PushOpacity((1 - lp) * 0.9);
            dc.DrawRoundedRectangle(_brushWhiteSoft, null, new Rect(960 - hw, _wordMidY + WordFont * 0.45, hw * 2, 3.4), 1.7, 1.7);
            dc.Pop();
        }
        // 永久渐变下划线
        if (t > 5.05)
        {
            double p = EaseOut(Clamp01((t - 5.05) / 0.42));
            double fullW = (_wordRight - _wordLeft) * 0.94;
            double half = fullW * 0.5 * p;
            dc.PushOpacity(0.9 * p);
            dc.DrawRoundedRectangle(_progressGrad, null, new Rect(960 - half, 800, half * 2, 3.0), 1.5, 1.5);
            dc.Pop();
        }

        // 副标题 / 终章文案
        double subIn = EaseOut((t - 5.22) / 0.45);
        if (subIn > 0.01)
        {
            bool finale = t >= FinaleAt;
            var ft = finale ? _finalSubtitleFt : _subtitleFt;
            double slide = (1 - subIn) * 10;
            dc.PushOpacity(subIn);
            dc.DrawText(ft, new Point(960 - ft.Width / 2, 832 + slide));
            dc.Pop();
        }
        // 终章：顶部 tag + 中文标语
        double fin = Clamp01((t - 6.96) / 0.4);
        if (fin > 0.01)
        {
            double e = EaseOut(fin);
            dc.PushOpacity(e * 0.95);
            dc.DrawText(_finaleTag, new Point(960 - _finaleTag.Width / 2, 862 + (1 - e) * 8));
            dc.Pop();

            dc.PushOpacity(e * (0.95 + 0.05 * hitP));
            dc.PushTransform(new TranslateTransform((1 - e) * 18 * (Hash(seed, 71) * 2 - 1) * 0.2, (1 - e) * 12));
            dc.DrawGeometry(null, _quoteGlowPink, _finaleQuoteGeo);
            dc.DrawGeometry(null, _quoteGlowCyan, _finaleQuoteGeo);
            dc.DrawGeometry(_quoteGrad, null, _finaleQuoteGeo);
            dc.Pop();
            dc.Pop();
            double expand = e * 72;
            dc.PushOpacity(0.58 * e);
            dc.DrawLine(_quoteLinePen, new Point(520 - expand, 922), new Point(540, 922));
            dc.DrawLine(_quoteLinePen, new Point(1380, 922), new Point(1400 + expand, 922));
            dc.Pop();
        }

        // 进度条（收尾 100%）
        DrawLogoProgress(dc, t, cutP, hitP);
    }

    private void DrawWordSheen(DrawingContext dc, double t, double start, double dur, Brush fill, double alphaMul, bool reverse)
    {
        double q = (t - start) / dur;
        if (q <= 0 || q >= 1) return;
        double wspan = _wordRight - _wordLeft;
        double bandW = 58;
        double bx = reverse ? _wordRight + 40 - q * (wspan + 80) : _wordLeft - 40 + q * (wspan + 80);
        dc.PushClip(new RectangleGeometry(new Rect(bx, WordTop - WordFont * 0.28, bandW, WordFont * 1.5)));
        dc.PushOpacity(Math.Sin(Math.PI * q) * alphaMul);
        dc.DrawGeometry(fill, null, _wordGeo);
        dc.Pop();
        dc.Pop();
    }

    private void DrawLogoProgress(DrawingContext dc, double t, double cutP, double hitP)
    {
        double fade = EaseOut((t - 3.1) / 0.5);
        if (fade <= 0.01) return;
        double p = Clamp01((t - 3.0) / (FinalHit - 3.0));
        int pct = (int)Math.Round(p * 100);
        bool ready = t >= FinalHit;
        double barX = 730, barW = 460, barY = 1012;
        // 终章定格时进度条/标签让位给主视觉（7.54s 后 0.35s 内淡出）
        double fadeEnd = (1 - Clamp01((t - FinalHit) / 0.22)) * (1 - 0.35 * Clamp01((t - 7.82) / 0.16));
        if (fadeEnd <= 0.01) return;

        dc.PushOpacity(fade * fadeEnd);
        string label = ready ? "SYSTEM READY  ·  STORM LOCKED  ·  100%" : $"INITIALIZING SYSTEM  ·  {pct:D2}%";
        var ft = Ft(label, FaceMonoBold, 16, ready ? _brushCyanSoft : SB(Color.FromArgb(0xCC, 0x8A, 0xE8, 0xFF)));
        dc.DrawText(ft, new Point(960 - ft.Width / 2, 974));
        dc.DrawLine(_progressTrackPen, new Point(barX, barY), new Point(barX + barW, barY));
        double fw = barW * (ready ? 1.0 : EaseInOut(p));
        if (fw > 1)
        {
            dc.DrawRoundedRectangle(_progressGrad, null, new Rect(barX, barY - 2, fw, 4), 2, 2);
            dc.DrawEllipse(_flashRadial, null, new Point(barX + fw, barY), 13, 13);
        }
        for (double sx = barX + 23; sx < barX + barW; sx += 23)
            dc.DrawLine(_progressTrackPen, new Point(sx, barY - 4), new Point(sx, barY + 4));
        dc.Pop();
    }

    // =====================================================================
    //  背景 / 粒子 / 冲击波 / 通用组件
    // =====================================================================
    private void DrawBackdrop(DrawingContext dc, double t, int mode)
    {
        dc.DrawRectangle(_bgBrush, null, new Rect(0, 0, DW, DH));
        // 缓慢流动的彩色雾光
        if (mode == 0)
        {
            dc.PushOpacity(0.55);
            dc.DrawEllipse(_bloomPink, null, new Point(300 + Math.Sin(t * 0.7) * 80, 210 + Math.Cos(t * 0.5) * 40), 760, 560);
            dc.DrawEllipse(_bloomCyan, null, new Point(1600 + Math.Cos(t * 0.6) * 90, 860 + Math.Sin(t * 0.8) * 50), 780, 620);
            dc.DrawEllipse(_bloomViolet, null, new Point(960 + Math.Sin(t * 0.4) * 120, 430), 800, 600);
            dc.Pop();
        }
        else
        {
            dc.PushOpacity(0.5);
            dc.DrawEllipse(_bloomViolet, null, new Point(960 + Math.Sin(t * 0.5) * 90, 470 + Math.Cos(t * 0.6) * 40), 900, 650);
            dc.DrawEllipse(_bloomPink, null, new Point(1700 + Math.Sin(t * 0.7) * 70, 240), 680, 520);
            dc.DrawEllipse(_bloomCyan, null, new Point(210 + Math.Cos(t * 0.6) * 80, 880), 720, 560);
            dc.Pop();
        }
    }

    private void DrawFloorGrid(DrawingContext dc, double t, double horizon, double alpha)
    {
        if (alpha <= 0.01) return;
        dc.PushOpacity(Math.Min(1, alpha));
        double flow = (t * 0.6) % 1.0;
        for (int i = 0; i < 12; i++)
        {
            double q = (i + flow) / 12.0;
            double y = horizon + (DH - horizon) * Math.Pow(q, 2.1);
            var pen = i % 3 == 0 ? _gridPenPink : _gridPen;
            dc.DrawLine(pen, new Point(0, y), new Point(DW, y));
        }
        for (int x = -16; x <= 16; x++)
        {
            double bx = 960 + x * 120;
            dc.DrawLine(x % 2 == 0 ? _gridPen : _gridPenPink, new Point(960 + x * 26, horizon), new Point(bx, DH));
        }
        dc.DrawLine(_gridPen, new Point(0, horizon), new Point(DW, horizon));
        dc.DrawLine(_gridPenPink, new Point(0, horizon + 8), new Point(DW, horizon + 8));
        dc.Pop();
    }

    private void DrawDiagonalBands(DrawingContext dc, double t, double alpha)
    {
        dc.PushOpacity(Math.Min(1, alpha));
        double shift = (t * 90) % 420;
        dc.PushTransform(new TranslateTransform(shift - 300, 0));
        dc.PushTransform(new RotateTransform(-24, 960, 540));
        dc.DrawRectangle(_beamGrad1, null, new Rect(0, 160, 2500, 190));
        dc.PushTransform(new TranslateTransform(120, 420));
        dc.DrawRectangle(_beamGrad2, null, new Rect(0, 0, 2500, 130));
        dc.Pop();
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    private void DrawVortexRays(DrawingContext dc, double t, double boost, double alpha)
    {
        dc.PushOpacity(Math.Min(1, alpha));
        dc.PushTransform(new RotateTransform(t * 9.0, 960, 398));
        dc.DrawGeometry(null, _rayPen, _raysGeo);
        dc.PushOpacity(0.5);
        dc.PushTransform(new RotateTransform(-t * 16.0, 960, 398));
        dc.DrawGeometry(null, _hudPen, _raysGeo2);
        dc.Pop();
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    private void DrawDust(DrawingContext dc, double t, double mul)
    {
        double pulse = 0.8 + 0.2 * Math.Sin(t * 4.4);
        for (int i = 0; i < _dust.Length; i++)
        {
            var d = _dust[i];
            double x = (d.X + Math.Sin(t * 0.5 + d.Phase) * 26) % DW;
            if (x < 0) x += DW;
            double y = (d.Y - t * (8 + d.Speed * 6)) % DH;
            if (y < 0) y += DH;
            double tw = 0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(t * (0.9 + d.Speed) + d.Phase));
            double a = tw * mul * (0.35 + 0.4 * (i % 5) / 5.0) * pulse;
            dc.PushOpacity(Math.Min(1, a));
            dc.DrawEllipse(_sparkBrushes[d.Bucket], null, new Point(x, y), d.R, d.R);
            dc.Pop();
            if (i % 9 == 0)
            {
                double gs = 3 + tw * 5;
                dc.PushOpacity(Math.Min(1, a * 0.8));
                dc.DrawLine(_sparkCorePen, new Point(x - gs, y), new Point(x + gs, y));
                dc.DrawLine(_sparkCorePen, new Point(x, y - gs), new Point(x, y + gs));
                dc.Pop();
            }
        }
    }

    private void DrawStreaks(DrawingContext dc, double t, double cx, double cy, double strength, double cycle, double scale)
    {
        if (strength <= 0.01) return;
        int step = strength > 0.5 ? 1 : 2;
        double baseT = t - PhaseCut;
        for (int i = 0; i < _streaks.Length; i += step)
        {
            var s = _streaks[i];
            double local = (baseT + s.Phase) % cycle;
            if (local < 0) local += cycle;
            double q = local / s.Dur;
            if (q <= 0 || q >= 1) continue;
            double angle = s.Angle + s.Swirl * q;
            double rad = s.R0 + (s.R1 - s.R0) * EaseInOut(Clamp01(q));
            double x = cx + Math.Cos(angle) * rad * scale;
            double y = cy + Math.Sin(angle) * rad * 0.86 * scale;
            double tailRad = rad + s.Trail * (0.4 + 0.6 * q);
            double tx = cx + Math.Cos(angle) * tailRad * scale;
            double ty = cy + Math.Sin(angle) * tailRad * 0.86 * scale;
            double a = Math.Sin(Math.PI * q) * Math.Min(1, strength);
            dc.PushOpacity(a * 0.8);
            dc.DrawLine(_streakGlowPen, new Point(tx, ty), new Point(x, y));
            dc.PushOpacity(0.9);
            dc.DrawLine(_streakCorePen, new Point(tx, ty), new Point(x, y));
            dc.Pop();
            dc.DrawEllipse(_flashRadial, null, new Point(x, y), 14 * scale, 14 * scale);
            dc.Pop();
        }
    }

    private void DrawOrbit(DrawingContext dc, double t)
    {
        double fadeIn = EaseOut((t - 3.35) / 0.7);
        if (fadeIn <= 0.01) return;
        double fadeOut = 1 - 0.42 * EaseInOut(Clamp01((t - 7.0) / 0.9));
        for (int i = 0; i < _orbit.Length; i++)
        {
            var o = _orbit[i];
            double ang = o.A0 + o.Omega * t;
            double depth = Math.Sin(ang);
            double rx = o.R * 1.36, ry = o.R * 0.72;
            double x = 960 + Math.Cos(ang) * rx;
            double y = 400 + depth * ry;
            double tw = 0.7 + 0.3 * Math.Sin(t * 3.2 + o.Phase);
            double a = o.Alpha * fadeIn * fadeOut * (0.4 + 0.6 * (0.5 + 0.5 * depth)) * tw;
            if (a <= 0.015) continue;
            double angPrev = ang - Math.Sign(o.Omega) * 0.26;
            var prev = new Point(960 + Math.Cos(angPrev) * rx, 400 + Math.Sin(angPrev) * ry);
            dc.PushOpacity(a * 0.55);
            dc.DrawLine(_orbitTrailPen, prev, new Point(x, y));
            dc.Pop();
            var ft = _tokens[o.Tok];
            dc.PushOpacity(Math.Min(1, a));
            dc.DrawText(ft, new Point(x - ft.Width / 2, y - ft.Height / 2));
            dc.Pop();
            if (i % 6 == 0)
            {
                dc.PushOpacity(Math.Min(1, a * 0.7));
                dc.DrawLine(_sparkCorePen, new Point(x - 8, y), new Point(x + 8, y));
                dc.DrawLine(_sparkCorePen, new Point(x, y - 8), new Point(x, y + 8));
                dc.Pop();
            }
        }
    }

    private void DrawConverge(DrawingContext dc, double t)
    {
        if (t < 2.94 || t > 4.24) return;
        for (int i = 0; i < _converge.Length; i++)
        {
            var c = _converge[i];
            double p = (t - c.Delay) / c.Dur;
            if (p <= 0 || p >= 1) continue;
            double ease = p * p;
            double rad = c.R0 + (c.R1 - c.R0) * ease;
            double ang = c.Angle + c.Swirl * p;
            double x = 960 + rad * Math.Cos(ang);
            double y = 398 + rad * Math.Sin(ang) * 0.88;
            double a = Math.Sin(Math.PI * Math.Min(1, p)) * 0.95;
            double pp = Math.Max(0, p - 0.09);
            double pr = c.R0 + (c.R1 - c.R0) * pp * pp;
            double pa = c.Angle + c.Swirl * pp;
            var prev = new Point(960 + pr * Math.Cos(pa), 398 + pr * Math.Sin(pa) * 0.88);
            dc.PushOpacity(a * 0.55);
            dc.DrawLine(i % 3 == 0 ? _streakCorePen : _orbitTrailPen, prev, new Point(x, y));
            dc.Pop();
            var ft = _tokens[c.Tok];
            dc.PushOpacity(Math.Min(1, a));
            dc.DrawText(ft, new Point(x - ft.Width / 2, y - ft.Height / 2));
            dc.Pop();
            if (i % 5 == 0)
            {
                dc.PushOpacity(a * 0.8);
                dc.DrawEllipse(_flashRadial, null, new Point(x, y), 18, 18);
                dc.Pop();
            }
        }
    }

    private void DrawSparks(DrawingContext dc, double t)
    {
        for (int i = 0; i < _sparks.Length; i++)
        {
            var s = _sparks[i];
            double local = (t - s.Trigger) / s.Life;
            if (local <= 0 || local >= 1) continue;
            double q = 1 - Math.Pow(1 - local, 2.4);
            double r1 = s.Dist * q;
            double r2 = Math.Max(40, r1 - s.Len * (0.35 + 0.65 * q) * (1 - local * 0.5));
            var p1 = new Point(960 + Math.Cos(s.Angle) * r1, s.CY + Math.Sin(s.Angle) * r1 * 0.86);
            var p2 = new Point(960 + Math.Cos(s.Angle) * r2, s.CY + Math.Sin(s.Angle) * r2 * 0.86);
            double a = Math.Pow(1 - local, 1.5);
            dc.PushOpacity(Math.Min(1, a));
            dc.DrawLine(_sparkGlowPen, p2, p1);
            dc.PushOpacity(0.9);
            dc.DrawLine(_sparkPens[s.Bucket], p2, p1);
            dc.Pop();
            dc.Pop();
        }
    }

    private void DrawShock(DrawingContext dc, double t, double trigger, double dur, double maxR, double strength, int rays)
    {
        double local = (t - trigger) / dur;
        if (local <= 0 || local >= 1) return;
        double e = EaseOut(local);
        double r = 150 + (maxR - 150) * e;
        double a = (1 - local) * (1 - local) * strength;
        dc.PushOpacity(Math.Min(1, a * 0.95));
        dc.DrawEllipse(null, _ringGlowPen, new Point(960, 398), r, r * 0.96);
        dc.DrawEllipse(null, _ringCorePen, new Point(960, 398), r * 0.985, r * 0.945);
        dc.Pop();
        dc.PushOpacity(Math.Min(1, a * 0.45));
        dc.DrawEllipse(null, _ringEchoPen, new Point(960, 398), r * 0.8, r * 0.76);
        dc.Pop();

        // 冲击射线
        dc.PushOpacity(Math.Min(1, a * 0.9));
        int count = rays;
        for (int i = 0; i < count; i++)
        {
            double ang = (i + Hash(i, (int)(trigger * 30)) * 0.6) / count * Math.PI * 2;
            double inner = 150 + 330 * e + Hash(i + 9, (int)(trigger * 30)) * 60;
            double len = 40 + 150 * e * (0.5 + Hash(i + 3, (int)(trigger * 30)) * 0.7);
            var p1 = new Point(960 + Math.Cos(ang) * inner, 398 + Math.Sin(ang) * inner * 0.9);
            var p2 = new Point(960 + Math.Cos(ang) * (inner + len), 398 + Math.Sin(ang) * (inner + len) * 0.9);
            dc.DrawLine(_rayPen, p1, p2);
        }
        dc.Pop();
    }

    private void DrawScanRing(DrawingContext dc, double t)
    {
        if (t < 4.06 || t > 4.9) return;
    }

    private void DrawVerticalShaft(DrawingContext dc, double t, double intensity)
    {
        if (intensity <= 0.03) return;
        dc.PushOpacity(Math.Min(1, intensity * 0.8));
        dc.DrawEllipse(_vShaft, null, new Point(960, 386), 44, 470);
        dc.PushOpacity(0.55);
        dc.DrawEllipse(_vShaft, null, new Point(960, 386), 16, 520);
        dc.Pop();
        dc.Pop();
    }

    private void DrawFlare(DrawingContext dc, double t, double lockP, double slamP, double cutP, double hitP)
    {
        double flare = 0.75 * lockP + 0.55 * slamP + 0.95 * cutP + 0.9 * hitP + 0.35 * Pulse(t, 0.0, 0.07) + 0.45 * Pulse(t, 2.90, 0.08);
        if (flare <= 0.035) return;
        double sx = 0.3 + 0.9 * Math.Min(1, flare * 1.5);
        dc.PushOpacity(Math.Min(1, flare * 1.12));
        dc.PushTransform(new TranslateTransform(0, 390));
        dc.PushTransform(new ScaleTransform(sx, 1, 0, 0));
        dc.DrawRectangle(_flareWide, null, new Rect(-DW * 0.56, -44, DW * 1.12, 88));
        dc.DrawRectangle(_flareCore, null, new Rect(-DW * 0.56, -13, DW * 1.12, 26));
        dc.DrawRectangle(_flareCore, null, new Rect(-DW * 0.56, -3, DW * 1.12, 6));
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    private void DrawHudFrame(DrawingContext dc, double t, double alpha)
    {
        dc.PushOpacity(alpha * EaseOut(t / 0.4));
        // 角标
        double m = 46, len = 42;
        dc.DrawLine(_cornerPen, new Point(m, m + len), new Point(m, m)); dc.DrawLine(_cornerPen, new Point(m, m), new Point(m + len, m));
        dc.DrawLine(_cornerPen, new Point(DW - m - len, m), new Point(DW - m, m)); dc.DrawLine(_cornerPen, new Point(DW - m, m), new Point(DW - m, m + len));
        dc.DrawLine(_cornerPen, new Point(m, DH - m - len), new Point(m, DH - m)); dc.DrawLine(_cornerPen, new Point(m, DH - m), new Point(m + len, DH - m));
        dc.DrawLine(_cornerPen, new Point(DW - m - len, DH - m), new Point(DW - m, DH - m)); dc.DrawLine(_cornerPen, new Point(DW - m, DH - m), new Point(DW - m, DH - m - len));
        // 顶底细线
        dc.DrawLine(_bracketPen, new Point(m + len + 16, m), new Point(DW * 0.42, m));
        dc.DrawLine(_bracketPen, new Point(DW * 0.58, m), new Point(DW - m - len - 16, m));
        dc.DrawLine(_bracketPen, new Point(m + len + 16, DH - m), new Point(DW * 0.42, DH - m));
        dc.DrawLine(_bracketPen, new Point(DW * 0.58, DH - m), new Point(DW - m - len - 16, DH - m));
        // 顶部刻度
        for (int i = 0; i < 24; i++)
        {
            double x = 240 + i * 62;
            if (x > DW - 240) break;
            dc.DrawLine(i % 4 == 0 ? _hudPenPink : _hudPen, new Point(x, m), new Point(x, m + (i % 4 == 0 ? 9 : 5)));
        }
        for (int i = 0; i < 24; i++)
        {
            double x = 240 + i * 62;
            if (x > DW - 240) break;
            dc.DrawLine(_hudPen, new Point(x, DH - m), new Point(x, DH - m - 5));
        }
        dc.DrawText(_hudTl, new Point(m + 4, 66));
        dc.DrawText(_hudBl, new Point(m + 4, DH - 72));
        dc.Pop();
    }

    private void DrawCornerSlashes(DrawingContext dc, double t, double strength)
    {
        dc.PushOpacity(Math.Min(0.85, 0.35 + 0.3 * strength));
        double slide = (t * 60) % 260;
        dc.PushTransform(new TranslateTransform(0, slide * 0.6));
        dc.DrawLine(_hudPenPink, new Point(40, 322), new Point(170, 322));
        dc.DrawLine(_hudPenPink, new Point(48, 330), new Point(128, 330));
        dc.Pop();
        dc.PushTransform(new TranslateTransform(0, -slide * 0.5));
        dc.DrawLine(_hudPen, new Point(DW - 150, 706), new Point(DW - 40, 706));
        dc.DrawLine(_hudPen, new Point(DW - 118, 714), new Point(DW - 40, 714));
        dc.Pop();
        dc.Pop();
    }

    private void DrawGlobalFx(DrawingContext dc, double t)
    {
        int seed = (int)Math.Round(t * 30);
        double g = GlitchAt(t);

        // 横向故障条 / 扫描条
        if (g > 0.32)
        {
            int bars = 3 + (int)(Math.Min(1.2, g) * 5);
            for (int k = 0; k < bars; k++)
            {
                double u = Hash(k * 11 + seed, 5);
                double bh = 2 + Hash(k * 13 + seed, 9) * (8 + 26 * g);
                double y = 20 + u * (DH - 60);
                double bw = DW * (0.25 + Hash(k * 7 + seed, 13) * 0.75);
                double x = (Hash(k * 5 + seed, 17) * 2 - 1) * 120 + (k % 2 == 0 ? 0 : DW - bw);
                dc.PushOpacity(Math.Min(0.9, 0.25 + g * 0.55));
                dc.DrawRectangle(k % 3 == 0 ? _bandGradCyan : (k % 3 == 1 ? _bandGradPink : _brushWhiteSoft), null, new Rect(x, y, bw, bh));
                dc.Pop();
            }
            int bars2 = 2 + (int)(Math.Min(1.2, g) * 4);
            for (int k = 0; k < bars2; k++)
            {
                double y = Hash(k * 17 + seed, 29) * DH;
                double bh = 1.5 + Hash(k * 3 + seed, 37) * 5.5 * g;
                double bw = DW * (0.15 + 0.55 * Hash(k * 9 + seed, 41));
                double x = Hash(k * 5 + seed, 43) * (DW - bw);
                dc.PushOpacity(Math.Min(0.85, 0.4 + g * 0.35));
                dc.DrawRectangle(k % 2 == 0 ? _brushCyanSoft : _brushWhiteSoft, null, new Rect(x, y, bw, bh));
                dc.Pop();
            }
        }

        // 切场瞬间的横向撕裂黑条（2.76–3.04s）
        if (t > 2.74 && t < 3.06)
        {
            double q = t < 2.90 ? EaseIn(Clamp01((t - 2.74) / 0.16)) : 1 - EaseOut(Clamp01((t - 2.90) / 0.16));
            int n = 5 + (int)(q * 8);
            for (int k = 0; k < n; k++)
            {
                double y = Hash(k * 13 + seed, 51) * DH;
                double bh = 4 + Hash(k * 7 + seed, 53) * 54 * q;
                double shift = (Hash(k * 3 + seed, 57) * 2 - 1) * 46 * q;
                dc.PushOpacity(Math.Min(0.95, 0.35 + 0.6 * q));
                dc.DrawRectangle(k % 3 == 0 ? _brushPinkSoft : (k % 3 == 1 ? _brushCyanSoft : Brushes.Black), null, new Rect(shift, y, DW, bh));
                dc.Pop();
            }
        }

        // 闪白 + 径向光晕
        double flash = FlashAt(t);
        if (flash > 0.012)
        {
            dc.PushOpacity(Math.Min(0.94, flash));
            dc.DrawRectangle(_brushWhite, null, new Rect(0, 0, DW, DH));
            dc.PushOpacity(0.7);
            dc.DrawRectangle(_flashRadial, null, new Rect(0, 0, DW, DH));
            dc.Pop();
            dc.Pop();
        }

        // 电影颗粒 + 扫描线 + 暗角
        dc.PushOpacity(0.52);
        dc.DrawImage(_grain[seed & 1], new Rect(0, 0, DW, DH));
        dc.Pop();
        dc.PushOpacity(0.55);
        dc.DrawGeometry(null, _scanPen, _scanGeo);
        dc.Pop();
        dc.DrawRectangle(_vigBrush, null, new Rect(0, 0, DW, DH));

        // 收尾淡出（最后 0.16s 压暗到黑，主界面 0.43s 交叉淡入）
        if (t > 7.82)
        {
            double fade = EaseInOut(Clamp01((t - 7.82) / 0.17));
            dc.PushOpacity(fade * 0.98);
            dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, DW, DH));
            dc.Pop();
            // 同时叠加故障黑条收拢
            if (fade < 0.85)
            {
                for (int k = 0; k < 7; k++)
                {
                    double y = Hash(k * 17 + seed, 61) * DH;
                    double bh = 6 + Hash(k * 11 + seed, 67) * 46 * fade;
                    dc.PushOpacity(0.5 * fade);
                    dc.DrawRectangle(k % 2 == 0 ? _brushCyanSoft : _brushPinkSoft, null, new Rect(0, y, DW, bh));
                    dc.Pop();
                }
            }
        }
    }

    // =====================================================================
    //  时间/工具函数
    // =====================================================================
    private static double FlashAt(double t)
    {
        double f = 0.96 * Pulse(t, 0.0, 0.060)
                 + 0.30 * Pulse(t, 0.58, 0.045)
                 + 0.22 * Pulse(t, 1.16, 0.045)
                 + 0.34 * Pulse(t, 1.74, 0.050)
                 + 0.30 * Pulse(t, 2.32, 0.050)
                 + 0.88 * Pulse(t, 2.90, 0.070)
                 + 0.18 * Pulse(t, 3.48, 0.040)
                 + 0.86 * Pulse(t, 4.06, 0.070)
                 + 0.18 * Pulse(t, 4.64, 0.040)
                 + 0.66 * Pulse(t, 5.22, 0.055)
                 + 0.36 * Pulse(t, 5.80, 0.050)
                 + 0.22 * Pulse(t, 6.38, 0.045)
                 + 0.90 * Pulse(t, 6.96, 0.075)
                 + 0.80 * Pulse(t, 7.54, 0.060);
        return Math.Min(0.95, f);
    }

    private static double GlitchAt(double t)
    {
        double g = 0.16
                 + 0.95 * Pulse(t, 0.0, 0.08)
                 + 0.35 * Pulse(t, 0.58, 0.05)
                 + 0.55 * Pulse(t, 1.16, 0.06)
                 + 0.55 * Pulse(t, 1.74, 0.06)
                 + 0.62 * Pulse(t, 2.32, 0.065)
                 + 0.95 * Pulse(t, 2.90, 0.075)
                 + 0.25 * Pulse(t, 3.48, 0.05)
                 + 0.90 * Pulse(t, 4.06, 0.07)
                 + 0.28 * Pulse(t, 4.64, 0.05)
                 + 0.72 * Pulse(t, 5.22, 0.055)
                 + 0.86 * Pulse(t, 5.80, 0.07)
                 + 0.42 * Pulse(t, 6.38, 0.055)
                 + 0.92 * Pulse(t, 6.96, 0.075)
                 + 0.78 * Pulse(t, 7.54, 0.06);
        // 阶段末尾的预撕裂
        g += 0.55 * EaseIn(Clamp01((t - 2.70) / 0.20)) * (t < 2.90 ? 1 : 0);
        g += 0.45 * EaseIn(Clamp01((t - 7.84) / 0.12));
        // 轻微环境闪烁
        g += 0.10 * (0.5 + 0.5 * Math.Sin(t * 13.0));
        return Math.Min(1.35, g);
    }

    private static Matrix Camera(double zoom, double shake, double t)
    {
        var m = Matrix.Identity;
        double dx = shake * Math.Sin(t * 163.0);
        double dy = shake * Math.Cos(t * 137.0);
        m.ScaleAt(zoom, zoom, 960, 540);
        m.Translate(dx, dy);
        return m;
    }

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

    // ---------- 资源构建工具 ----------
    private static T Freeze<T>(T o) where T : Freezable { o.Freeze(); return o; }
    private static T Fz<T>(T o) where T : Freezable { o.Freeze(); return o; }
    private static SolidColorBrush SB(Color c) => Freeze(new SolidColorBrush(c));
    private static Pen FreezePen(Brush b, double w) => Freeze(new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });

    private static Brush MakeLinear(Point start, Point end, params (double Off, Color C)[] stops)
    {
        var b = new LinearGradientBrush { StartPoint = start, EndPoint = end };
        foreach (var s in stops) b.GradientStops.Add(new GradientStop(s.C, s.Off));
        return Freeze(b);
    }

    private static Brush MakeLinearAbs(Point start, Point end, params (double Off, Color C)[] stops)
    {
        var b = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = start, EndPoint = end };
        foreach (var s in stops) b.GradientStops.Add(new GradientStop(s.C, s.Off));
        return Freeze(b);
    }

    private static Brush MakeHalo(Color center, Color mid, Color edge)
    {
        var b = new RadialGradientBrush { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5), RadiusX = 0.5, RadiusY = 0.5 };
        b.GradientStops.Add(new GradientStop(center, 0));
        b.GradientStops.Add(new GradientStop(mid, 0.45));
        b.GradientStops.Add(new GradientStop(edge, 1));
        return Freeze(b);
    }

    private static FormattedText Ft(string text, Typeface face, double size, Brush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush, 1.0);

    private static Geometry BuildCenteredGeo(string text, Typeface face, double size, double top)
    {
        var ft = Ft(text, face, size, Brushes.White);
        var geo = ft.BuildGeometry(new Point(960 - ft.Width / 2.0, top));
        geo.Freeze();
        return geo;
    }

    private static Geometry BuildTicks(double cx, double cy, double radius, int count, double minorLen, double majorLen, double majorEvery)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            for (int i = 0; i < count; i++)
            {
                double a = i * Math.PI * 2 / count;
                bool major = i % (int)majorEvery == 0;
                double len = major ? majorLen : minorLen;
                c.BeginFigure(new Point(cx + Math.Cos(a) * radius, cy + Math.Sin(a) * radius), false, false);
                c.LineTo(new Point(cx + Math.Cos(a) * (radius + len), cy + Math.Sin(a) * (radius + len)), true, true);
            }
        }
        g.Freeze();
        return g;
    }

    private static Geometry BuildRays(double cx, double cy, int count, double r0, double r1, double phase)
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

    private static BitmapSource BuildGrain(int w, int h, int seed)
    {
        var rng = new Random(seed);
        int stride = w * 4;
        var buf = new byte[stride * h];
        for (int i = 0; i < w * h; i++)
        {
            byte a = (byte)rng.Next(0, 34);
            bool white = rng.Next(0, 3) != 0;
            byte v = white ? a : (byte)0;
            buf[i * 4] = v;
            buf[i * 4 + 1] = v;
            buf[i * 4 + 2] = v;
            buf[i * 4 + 3] = a;
        }
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, buf, stride);
        bmp.Freeze();
        return bmp;
    }

    // ---------- 粒子定义 ----------
    private sealed class StreakFx
    {
        public double Angle, R0, R1, Phase, Dur, Trail, Swirl;
        public int Bucket;
    }

    private sealed class SparkFx
    {
        public double Trigger, Angle, Dist, Len, Life, CY;
        public int Bucket;
    }

    private sealed class OrbitTok
    {
        public int Tok;
        public double A0, R, Omega, Phase, Alpha;
    }

    private sealed class ConvergeTok
    {
        public int Tok;
        public double Angle, R0, R1, Delay, Dur, Swirl;
    }

    // ---------- Logo 绑定（精确六笔 + 分层画笔 + 缓存几何） ----------
    private sealed class LogoRig
    {
        public readonly double Cx, Cy, L, Sw;
        public readonly Point[][] Pts;
        public readonly double[] Cum;
        public readonly Geometry[] FullStrokeGeo;
        public readonly Geometry FullGeo;
        public readonly Pen CorePen, HotPen, GlowWidePen, GlowPinkPen, GlowCyanPen, NeonEdgePen;
        public readonly Pen GhostCyanPen, GhostPinkPen, GlitchWhitePen, TrailPen;
        public readonly Brush HeadHalo;

        public LogoRig(double cx, double cy, double l, double sw)
        {
            Cx = cx; Cy = cy; L = l; Sw = sw;
            int n = LogoMark.Strokes.Length;
            Pts = new Point[n][];
            Cum = new double[n];
            FullStrokeGeo = new Geometry[n];
            for (int i = 0; i < n; i++)
            {
                var pts = LogoMark.MapStroke(LogoMark.Strokes[i], cx, cy, l);
                Pts[i] = pts;
                double len = 0;
                for (int j = 1; j < pts.Length; j++) len += (pts[j] - pts[j - 1]).Length;
                Cum[i] = len;
            }
            for (int i = 0; i < n; i++) FullStrokeGeo[i] = Partial(i, 0, Cum[i]);
            FullGeo = LogoMark.BuildGeometry(cx, cy, l);
            FullGeo.Freeze();

            double boxH = l * LogoMark.Aspect;
            var coreBrush = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = new Point(cx - l * 0.55, cy - boxH * 0.55),
                EndPoint = new Point(cx + l * 0.55, cy + boxH * 0.55)
            };
            coreBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xFF, 0xFF), 0.0));
            coreBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0xD9, 0xF8, 0xFF), 0.34));
            coreBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0xA5, 0xF3, 0xFC), 0.56));
            coreBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xF1, 0xFB), 0.8));
            coreBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xD1, 0xEC), 1.0));
            coreBrush.Freeze();

            CorePen = Pen(coreBrush, sw);
            HotPen = Pen(SB(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)), sw * 0.32);
            GlowWidePen = Pen(SB(Color.FromArgb(0x24, 0x8B, 0x5C, 0xF6)), sw * 5.4);
            GlowPinkPen = Pen(SB(Color.FromArgb(0x46, 0xFF, 0x2E, 0x88)), sw * 3.5);
            GlowCyanPen = Pen(SB(Color.FromArgb(0x5C, 0x22, 0xD3, 0xEE)), sw * 2.3);
            NeonEdgePen = Pen(SB(Color.FromArgb(0xB8, 0xFF, 0x4D, 0x9A)), sw * 1.12);
            GhostCyanPen = Pen(SB(Color.FromArgb(0xD0, 0x22, 0xD3, 0xEE)), sw * 1.06);
            GhostPinkPen = Pen(SB(Color.FromArgb(0xD0, 0xFF, 0x2E, 0x88)), sw * 1.06);
            GlitchWhitePen = Pen(SB(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF)), sw * 1.1);
            TrailPen = Pen(SB(Color.FromArgb(0x90, 0x67, 0xE8, 0xF9)), sw * 1.16);
            HeadHalo = MakeHalo(Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x66, 0x22, 0xD3, 0xEE), Color.FromArgb(0x00, 0x22, 0xD3, 0xEE));
        }

        private static Pen Pen(Brush b, double w) => Freeze(new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });

        public Point PointAt(int idx, double dist)
        {
            var pts = Pts[idx];
            double acc = 0;
            for (int j = 1; j < pts.Length; j++)
            {
                double seg = (pts[j] - pts[j - 1]).Length;
                if (dist <= acc + seg || j == pts.Length - 1)
                {
                    double r = Math.Min(1, Math.Max(0, (dist - acc) / seg));
                    return new Point(pts[j - 1].X + (pts[j].X - pts[j - 1].X) * r, pts[j - 1].Y + (pts[j].Y - pts[j - 1].Y) * r);
                }
                acc += seg;
            }
            return pts[^1];
        }

        public Geometry Partial(int idx, double fromDist, double toDist)
        {
            var pts = Pts[idx];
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
    }
}
