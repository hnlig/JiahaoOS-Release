using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IntroVideo;

/// <summary>
/// 掌纹登录界面离线渲染器（1920×1080 设计坐标，5.00 s / 150 帧 @30fps）：
/// 深蓝极光/冷青生物识别全息风格（与手机开机页的清冷一致，区别于赛博故障 Logo 视频）。
/// 粒子汇聚成手掌 + 掌纹脊线扫描 + 指纹螺旋 + 全息 HUD/轨道环 + 身份验证通过定格。
/// </summary>
internal sealed class PalmRenderer
{
    private const double DW = 1920, DH = 1080;
    private const double Cx = 960, PCy = 448, Duration = 5.0;
    // 白板大屏适配布局：主验证区缩至 0.76 倍并居左，右侧为掌纹大小紧凑验证点（0.37 倍小掌）
    private const double MainCx = 636, MainCy = 470, MainScale = 0.76;
    private const double PadCx = 1436, PadCy = 466, PadScale = 0.37;
    private readonly bool _idle;

    private readonly int _pxW, _pxH;
    private readonly double _s;

    private static readonly Color ColWhite = Color.FromRgb(0xF4, 0xFB, 0xFF);
    private static readonly Color ColIce = Color.FromRgb(0x9F, 0xE8, 0xFF);
    private static readonly Color ColCyan = Color.FromRgb(0x22, 0xD3, 0xEE);
    private static readonly Color ColMint = Color.FromRgb(0x34, 0xD3, 0x99);
    private static readonly Color ColViolet = Color.FromRgb(0x8B, 0x5C, 0xF6);
    private static readonly Color ColPink = Color.FromRgb(0xFF, 0x6E, 0xC8);

    private static readonly Typeface FaceZh = new(new FontFamily("Microsoft YaHei UI, Segoe UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface FaceMono = new(new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface FaceMonoBold = new(new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    // ---------- 手掌几何 ----------
    private readonly Geometry _handGeo;
    private readonly Point[] _heart, _head, _life, _fate;
    private readonly double[] _heartCum, _headCum, _lifeCum, _fateCum;
    private readonly (double X, double Y, double R)[] _whorls;

    // ---------- 资源 ----------
    private readonly Brush _bg, _vig, _bloomCyan, _bloomViolet, _bloomMint, _zoomGlow, _handFill, _handFillInner;
    private readonly Brush _titleGrad, _ringGradBefore, _ringGradDone, _scanBand, _spotCone, _curveHeartBrush, _curveLifeBrush, _curveHeadBrush, _curveFateBrush;
    private readonly Pen _handGlowWide, _handGlowSoft, _handOutline, _ridgeBasePen, _ridgeLitPen, _ridgeHotPen, _ridgeFingerPen;
    private readonly Pen _heartGlow, _heartPen, _headGlow, _headPen, _lifeGlow, _lifePen, _fateGlow, _fatePen;
    private readonly Pen _scanLinePen, _scanLineGlow, _titleGlowCyan, _reticlePen, _reticlePenDim, _bracketPen, _leaderPen;
    private readonly Pen _progressGlowPen, _progressCorePen;
    private readonly Brush _titleSheen, _hudBrush, _hudDimBrush, _statusOkBrush, _starGlow;
    private readonly Pen[] _sparkPens;
    private readonly Brush[] _sparkBrushes;
    private readonly Pen _padGlowWidePen, _padGlowSoftPen, _padOutlinePen, _padRidgePen, _padRidgeLitPen, _padHotPen;
    private readonly Pen _padLifePen, _padHeadPen, _padHeartPen, _padFatePen, _padRingPen, _padRingDimPen, _linkPen;
    private readonly Pen _rayPenCyan, _rayPenViolet, _pulsePenCyan, _pulsePenMint, _emberGlowPen;
    private readonly Brush _padBgFill, _padLabelBrush;
    private readonly FormattedText _hudTl, _hudTr, _titleEn, _statusA, _statusB, _statusC, _statusD, _statusOk, _hintSub, _statusIdle;
    private readonly FormattedText _padLabelZh, _padLabelEn;
    private readonly FormattedText[] _sideLeft, _sideRight, _sideLeftVal;
    private readonly StreamGeometry _reticleGeo;
    private readonly Geometry _titleGeo;
    private readonly Point _titleCenter = new(960, 842);

    // ---------- 粒子 ----------
    private readonly PalmParticle[] _palmParts;
    private readonly Mote[] _motes;
    private readonly Mote[] _bokeh;
    private readonly Mote[] _embers;
    private readonly Mote[] _starCrosses;
    private readonly BurstSpark[] _bursts;
    private readonly BurstSpark[] _padBursts;
    private readonly BitmapSource[] _grain = new BitmapSource[2];
    private readonly Random _rng = new(20261227);

    private readonly struct PalmParticle
    {
        public readonly double Sx, Sy, Tx, Ty, Delay, Dur, Phase, TwSpeed, Drift, Size;
        public readonly int Bucket;
        public PalmParticle(double sx, double sy, double tx, double ty, double delay, double dur, double phase, double twSpeed, double drift, double size, int bucket)
        { Sx = sx; Sy = sy; Tx = tx; Ty = ty; Delay = delay; Dur = dur; Phase = phase; TwSpeed = twSpeed; Drift = drift; Size = size; Bucket = bucket; }
    }

    private readonly struct Mote
    {
        public readonly double X, Y, R, Phase, Speed, Vx, Vy;
        public readonly int Bucket;
        public Mote(double x, double y, double r, double phase, double speed, double vx, double vy, int bucket)
        { X = x; Y = y; R = r; Phase = phase; Speed = speed; Vx = vx; Vy = vy; Bucket = bucket; }
    }

    private readonly struct BurstSpark
    {
        public readonly double Angle, Dist, Delay, Life, Width;
        public readonly int Bucket;
        public BurstSpark(double a, double d, double delay, double life, double w, int bucket)
        { Angle = a; Dist = d; Delay = delay; Life = life; Width = w; Bucket = bucket; }
    }

    public PalmRenderer(int pixelWidth, int pixelHeight, bool idle = false)
    {
        _idle = idle;
        _pxW = pixelWidth;
        _pxH = pixelHeight;
        _s = pixelWidth / DW;

        // ---------- 手掌轮廓（掌心 + 五指胶囊合并） ----------
        Geometry acc = new RectangleGeometry(new Rect(Cx - 142, PCy - 88, 284, 336), 108, 108);
        var fingers = new (double Bx, double By, double W, double Len, double Deg)[]
        {
            (Cx - 98, PCy - 48, 66, 248, -7),
            (Cx - 26, PCy - 58, 70, 286, -1),
            (Cx + 48, PCy - 53, 66, 260, 5),
            (Cx + 114, PCy - 28, 58, 200, 12),
            (Cx - 132, PCy + 152, 76, 196, -55)
        };
        var whorls = new List<(double, double, double)>();
        foreach (var f in fingers)
        {
            double rad = f.Deg * Math.PI / 180.0;
            double dx = Math.Sin(rad) * f.Len, dy = -Math.Cos(rad) * f.Len;
            double tx = f.Bx + dx, ty = f.By + dy;
            // 指尖向内 22px 作为指纹中心，半径按手指宽度
            double wx = tx - dx / f.Len * 24, wy = ty - dy / f.Len * 24;
            whorls.Add((wx, wy, f.W * 0.52));
            var g = new RectangleGeometry(new Rect(f.Bx - f.W / 2, f.By - f.Len, f.W, f.Len + 70), f.W / 2, f.W / 2);
            if (Math.Abs(f.Deg) > 0.01) g.Transform = new RotateTransform(f.Deg, f.Bx, f.By);
            acc = Geometry.Combine(acc, g, GeometryCombineMode.Union, null, 0.02, ToleranceType.Absolute);
        }
        _whorls = whorls.ToArray();
        acc.Freeze();
        _handGeo = acc;

        // ---------- 掌纹主线（三次贝塞尔采样） ----------
        _life = SampleBezier(new Point(Cx - 78, PCy - 46), new Point(Cx - 158, PCy + 42), new Point(Cx - 132, PCy + 168), new Point(Cx - 12, PCy + 224), 48);
        _head = SampleBezier(new Point(Cx - 112, PCy + 34), new Point(Cx - 42, PCy + 62), new Point(Cx + 48, PCy + 48), new Point(Cx + 112, PCy + 10), 46);
        _heart = SampleBezier(new Point(Cx + 120, PCy - 24), new Point(Cx + 62, PCy - 72), new Point(Cx - 6, PCy - 102), new Point(Cx - 56, PCy - 92), 44);
        _fate = SampleBezier(new Point(Cx - 6, PCy + 196), new Point(Cx + 4, PCy + 88), new Point(Cx + 16, PCy - 4), new Point(Cx + 8, PCy - 70), 40);
        _lifeCum = Cum(_life); _headCum = Cum(_head); _heartCum = Cum(_heart); _fateCum = Cum(_fate);

        // ---------- 背景/光晕 ----------
        var bg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0.35, 1) };
        bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x04, 0x0A, 0x16), 0));
        bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x06, 0x14, 0x27), 0.52));
        bg.GradientStops.Add(new GradientStop(Color.FromRgb(0x02, 0x05, 0x0C), 1));
        _bg = Freeze(bg);
        var vig = new RadialGradientBrush { Center = new Point(0.5, 0.47), GradientOrigin = new Point(0.5, 0.47), RadiusX = 0.76, RadiusY = 0.82 };
        vig.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0.40));
        vig.GradientStops.Add(new GradientStop(Color.FromArgb(0x55, 0x01, 0x03, 0x08), 0.78));
        vig.GradientStops.Add(new GradientStop(Color.FromArgb(0xEE, 0x00, 0x02, 0x05), 1));
        _vig = Freeze(vig);

        _bloomCyan = Halo(Color.FromArgb(0x5A, 0x22, 0xD3, 0xEE), Color.FromArgb(0x1E, 0x22, 0xD3, 0xEE), Color.FromArgb(0x00, 0x22, 0xD3, 0xEE));
        _bloomViolet = Halo(Color.FromArgb(0x4A, 0x8B, 0x5C, 0xF6), Color.FromArgb(0x18, 0x8B, 0x5C, 0xF6), Color.FromArgb(0x00, 0x8B, 0x5C, 0xF6));
        _bloomMint = Halo(Color.FromArgb(0x44, 0x34, 0xD3, 0x99), Color.FromArgb(0x16, 0x34, 0xD3, 0x99), Color.FromArgb(0x00, 0x34, 0xD3, 0x99));
        _zoomGlow = Halo(Color.FromArgb(0x8C, 0xDF, 0xF7, 0xFF), Color.FromArgb(0x38, 0x22, 0xD3, 0xEE), Color.FromArgb(0x00, 0x22, 0xD3, 0xEE));
        _starGlow = Halo(Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x55, 0x9F, 0xE8, 0xFF), Color.FromArgb(0x00, 0x67, 0xE8, 0xF9));

        var handFill = new LinearGradientBrush { StartPoint = new Point(0.3, 0), EndPoint = new Point(0.7, 1) };
        handFill.GradientStops.Add(new GradientStop(Color.FromArgb(0x1E, 0x67, 0xE8, 0xF9), 0));
        handFill.GradientStops.Add(new GradientStop(Color.FromArgb(0x12, 0x3B, 0x82, 0xF6), 0.55));
        handFill.GradientStops.Add(new GradientStop(Color.FromArgb(0x16, 0x34, 0xD3, 0x99), 1));
        _handFill = Freeze(handFill);
        _handFillInner = MakeHaloAbs(new Point(Cx, PCy + 10), 250, 300, Color.FromArgb(0x30, 0x22, 0xD3, 0xEE), Color.FromArgb(0x10, 0x8B, 0x5C, 0xF6), Color.FromArgb(0x00, 0x22, 0xD3, 0xEE));

        _curveHeartBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xE8, 0xFF, 0x9E, 0xDB)));
        _curveLifeBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xEE, 0xBF, 0xF3, 0xFF)));
        _curveHeadBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xE6, 0x9F, 0xF0, 0xE4)));
        _curveFateBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xC8, 0x9F, 0xE8, 0xFF)));

        _scanBand = Freeze(new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(0, 1),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0x00, 0x67, 0xE8, 0xF9), 0),
                new GradientStop(Color.FromArgb(0x55, 0x67, 0xE8, 0xF9), 0.42),
                new GradientStop(Color.FromArgb(0xCC, 0xE8, 0xFB, 0xFF), 0.5),
                new GradientStop(Color.FromArgb(0x55, 0x67, 0xE8, 0xF9), 0.58),
                new GradientStop(Color.FromArgb(0x00, 0x67, 0xE8, 0xF9), 1)
            }
        });
        var cone = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        cone.GradientStops.Add(new GradientStop(Color.FromArgb(0x30, 0x9F, 0xE8, 0xFF), 0));
        cone.GradientStops.Add(new GradientStop(Color.FromArgb(0x10, 0x67, 0xE8, 0xF9), 0.6));
        cone.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x22, 0xD3, 0xEE), 1));
        _spotCone = Freeze(cone);

        var titleGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        titleGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xFF, 0xFF), 0));
        titleGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0xCF, 0xF4, 0xFF), 0.5));
        titleGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0x9F, 0xE8, 0xFF), 1));
        _titleGrad = Freeze(titleGrad);
        _titleSheen = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)));
        _hudBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0x9F, 0xD8, 0xF5)));
        _hudDimBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x99, 0x6F, 0xA8, 0xCE)));
        _statusOkBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xF0, 0x9F, 0xF0, 0xE4)));

        _ringGradBefore = Freeze(new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
            GradientStops = { new GradientStop(Color.FromRgb(0x22, 0xD3, 0xEE), 0), new GradientStop(Color.FromRgb(0x8B, 0x5C, 0xF6), 0.55), new GradientStop(Color.FromRgb(0x67, 0xE8, 0xF9), 1) }
        });
        _ringGradDone = Freeze(new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
            GradientStops = { new GradientStop(Color.FromRgb(0x34, 0xD3, 0x99), 0), new GradientStop(Color.FromRgb(0x67, 0xE8, 0xF9), 0.55), new GradientStop(Color.FromRgb(0xBF, 0xF3, 0xFF), 1) }
        });

        // ---------- 画笔 ----------
        _handGlowWide = Pen(Color.FromArgb(0x22, 0x67, 0xE8, 0xF9), 26);
        _handGlowSoft = Pen(Color.FromArgb(0x40, 0x67, 0xE8, 0xF9), 11);
        var outlineBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
            GradientStops = { new GradientStop(Color.FromArgb(0xF0, 0xDF, 0xF8, 0xFF), 0), new GradientStop(Color.FromArgb(0xE0, 0x9F, 0xE8, 0xFF), 0.5), new GradientStop(Color.FromArgb(0xE6, 0x9F, 0xF0, 0xE4), 1) }
        };
        _handOutline = Pen(outlineBrush, 2.6);
        _ridgeBasePen = Pen(Color.FromArgb(0x1C, 0x9F, 0xE8, 0xFF), 1.0);
        _ridgeLitPen = Pen(Color.FromArgb(0x58, 0x9F, 0xE8, 0xFF), 1.15);
        _ridgeHotPen = Pen(Color.FromArgb(0xE8, 0xF2, 0xFD, 0xFF), 1.45);
        _ridgeFingerPen = Pen(Color.FromArgb(0x4C, 0xDF, 0xF6, 0xFF), 1.1);
        _heartGlow = Pen(Color.FromArgb(0x66, 0xFF, 0x9E, 0xDB), 8.5);
        _heartPen = Pen(_curveHeartBrush, 2.4);
        _headGlow = Pen(Color.FromArgb(0x55, 0x34, 0xD3, 0x99), 7.5);
        _headPen = Pen(_curveHeadBrush, 2.2);
        _lifeGlow = Pen(Color.FromArgb(0x66, 0x67, 0xE8, 0xF9), 9.0);
        _lifePen = Pen(_curveLifeBrush, 2.6);
        _fateGlow = Pen(Color.FromArgb(0x40, 0x67, 0xE8, 0xF9), 6.0);
        _fatePen = Pen(_curveFateBrush, 1.8);
        _scanLinePen = Pen(Color.FromArgb(0xF0, 0xF2, 0xFD, 0xFF), 2.2);
        _scanLineGlow = Pen(Color.FromArgb(0x55, 0x67, 0xE8, 0xF9), 12);
        _titleGlowCyan = Pen(Color.FromArgb(0x38, 0x67, 0xE8, 0xF9), 13);
        _reticlePen = Pen(Color.FromArgb(0x8A, 0x9F, 0xE8, 0xFF), 1.5);
        _reticlePenDim = Pen(Color.FromArgb(0x40, 0x67, 0xE8, 0xF9), 1.2);
        _bracketPen = Pen(Color.FromArgb(0x88, 0x8F, 0xD8, 0xF5), 1.8);
        _leaderPen = Pen(Color.FromArgb(0x58, 0x8F, 0xD8, 0xF5), 1.1);
        _progressGlowPen = Pen(Color.FromArgb(0x50, 0x67, 0xE8, 0xF9), 9);
        _progressCorePen = Pen(Color.FromArgb(0xE8, 0xF0, 0xFB, 0xFF), 2.4);

        // 粒子颜色桶：0 青 / 1 冰白 / 2 薄荷 / 3 紫 / 4 玫粉(少量)
        Color[] pcols = { ColCyan, ColIce, ColMint, ColViolet, ColPink };
        _sparkPens = new Pen[5];
        _sparkBrushes = new Brush[5];
        for (int i = 0; i < 5; i++)
        {
            byte a = i == 3 ? (byte)0xCC : (byte)0xE8;
            _sparkBrushes[i] = Freeze(new SolidColorBrush(Color.FromArgb(a, pcols[i].R, pcols[i].G, pcols[i].B)));
            _sparkPens[i] = Pen(Color.FromArgb(0xCC, pcols[i].R, pcols[i].G, pcols[i].B), 1.6);
        }

        // ---------- 文字 ----------
        _hudTl = Ft("JIAOHAO OS  //  PALM ACCESS", FaceMonoBold, 15.5, _hudBrush);
        _hudTr = Ft("BIOMETRIC GATE  ·  LOCAL ENGINE  ·  v2.1", FaceMono, 14.5, _hudDimBrush);
        _titleEn = Ft("P A L M   B I O M E T R I C   A U T H E N T I C A T I O N", FaceMonoBold, 14.5, SB(Color.FromArgb(0xD0, 0xA8, 0xDC, 0xF5)));
        _statusA = Ft("INITIALIZING BIOMETRIC SENSOR ...", FaceMonoBold, 16, _hudBrush);
        _statusB = Ft("HAND DETECTED  ·  ALIGNING PALM ...", FaceMonoBold, 16, _hudBrush);
        _statusC = Ft("SCANNING PALM RIDGE PATTERN ...", FaceMonoBold, 16, SB(Color.FromArgb(0xE8, 0x9F, 0xE8, 0xFF)));
        _statusD = Ft("CROSS-CHECKING ENCRYPTED RIDGE MAP ...", FaceMonoBold, 16, SB(Color.FromArgb(0xE8, 0xBF, 0xE9, 0xFF)));
        _statusOk = Ft("IDENTITY VERIFIED  ·  MATCH 99.97%  ·  ACCESS GRANTED", FaceMonoBold, 16, SB(Color.FromArgb(0xF5, 0xBF, 0xFF, 0xEA)));
        _hintSub = Ft("", FaceMono, 12, _hudDimBrush);
        _statusIdle = Ft("等待掌纹验证  ·  AWAITING PALM VERIFY", FaceMonoBold, 16, SB(Color.FromArgb(0xE8, 0xDF, 0xF6, 0xFF)));

        string[] leftLabels = { "BIOMETRIC SCAN", "RIDGE MAP", "DEPTH LAYER", "ENCRYPTION" };
        _sideLeft = new FormattedText[leftLabels.Length];
        _sideLeftVal = new FormattedText[leftLabels.Length];
        for (int i = 0; i < leftLabels.Length; i++) _sideLeft[i] = Ft(leftLabels[i], FaceMono, 13, _hudDimBrush);
        _sideRight = new FormattedText[4];
        _sideRight[0] = Ft("PTS  8,192", FaceMonoBold, 13, _hudBrush);
        _sideRight[1] = Ft("MODE  3D / IR", FaceMonoBold, 13, _hudBrush);
        _sideRight[2] = Ft("LOCK  AES-256", FaceMonoBold, 13, _hudBrush);
        _sideRight[3] = Ft("NODE  LOCAL", FaceMonoBold, 13, _hudBrush);

        // 标题艺术字几何（掌纹认证）
        _titleGeo = BuildTitleGeo("掌 纹 认 证", FaceZh, 38, 826);
        _titleGeo.Freeze();

        // 刻度/进度环几何
        var ret = new StreamGeometry();
        using (var c = ret.Open())
        {
            for (int i = 0; i < 72; i++)
            {
                double a = i * Math.PI * 2 / 72;
                bool major = i % 6 == 0;
                double r0 = 348, r1 = r0 + (major ? 18 : 7);
                c.BeginFigure(new Point(Cx + Math.Cos(a) * r0, PCy + Math.Sin(a) * r0), false, false);
                c.LineTo(new Point(Cx + Math.Cos(a) * r1, PCy + Math.Sin(a) * r1), true, true);
            }
        }
        ret.Freeze();
        _reticleGeo = ret;

        // ---------- 粒子：掌心粒子采样 ----------
        var rnd = _rng;
        var parts = new List<PalmParticle>(320);
        int tries = 0;
        while (parts.Count < 300 && tries++ < 9000)
        {
            double tx = Cx + (rnd.NextDouble() - 0.5) * 560;
            double ty = PCy + (rnd.NextDouble() - 0.5) * 640;
            if (!_handGeo.FillContains(new Point(tx, ty))) continue;
            // 让掌心/掌纹线附近更密：30% 沿主线采样
            var p = new Point(tx, ty);
            if (parts.Count % 3 == 0)
            {
                Point[] line = parts.Count % 9 == 0 ? _life : (parts.Count % 9 == 3 ? _heart : (parts.Count % 9 == 6 ? _head : _fate));
                var lp = line[rnd.Next(line.Length)];
                p = new Point(lp.X + (rnd.NextDouble() - 0.5) * 10, lp.Y + (rnd.NextDouble() - 0.5) * 10);
                if (!_handGeo.FillContains(p)) p = new Point(tx, ty);
            }
            double ang = rnd.NextDouble() * Math.PI * 2;
            double rad = 520 + rnd.NextDouble() * 560;
            double sx = Cx + Math.Cos(ang) * rad, sy = PCy + Math.Sin(ang) * rad * 0.86;
            int bucket = rnd.Next(100) < 52 ? 0 : (rnd.Next(100) < 48 ? 1 : (rnd.Next(100) < 55 ? 2 : (rnd.Next(100) < 85 ? 3 : 4)));
            parts.Add(new PalmParticle(
                sx, sy, p.X, p.Y,
                0.02 + rnd.NextDouble() * 0.95,
                0.58 + rnd.NextDouble() * 0.62,
                rnd.NextDouble() * Math.PI * 2,
                1.4 + rnd.NextDouble() * 2.6,
                (rnd.NextDouble() - 0.5) * 7,
                0.85 + rnd.NextDouble() * 1.75,
                bucket));
        }
        _palmParts = parts.ToArray();

        var motes = new List<Mote>(180);
        for (int i = 0; i < 150; i++)
        {
            double depth = rnd.NextDouble();
            motes.Add(new Mote(rnd.NextDouble() * DW, rnd.NextDouble() * DH,
                0.7 + depth * 2.1, rnd.NextDouble() * Math.PI * 2, 0.7 + rnd.NextDouble() * 2.1,
                (rnd.NextDouble() - 0.5) * 18 * (0.4 + depth), -(4 + rnd.NextDouble() * 12) * (0.4 + depth),
                rnd.Next(5)));
        }
        _motes = motes.ToArray();
        var bok = new List<Mote>(24);
        for (int i = 0; i < 20; i++)
            bok.Add(new Mote(rnd.NextDouble() * DW, rnd.NextDouble() * DH,
                16 + rnd.NextDouble() * 38, rnd.NextDouble() * Math.PI * 2, 0.4 + rnd.NextDouble() * 0.8,
                (rnd.NextDouble() - 0.5) * 12, -(3 + rnd.NextDouble() * 8), i % 4));
        _bokeh = bok.ToArray();

        var embers = new List<Mote>(90);
        for (int i = 0; i < 80; i++)
        {
            double ex, ey;
            if (i % 5 < 3)
            {
                double ang = rnd.NextDouble() * Math.PI * 2;
                double rad = 120 + rnd.NextDouble() * 360;
                double ccx = i % 2 == 0 ? MainCx : PadCx, ccy = i % 2 == 0 ? MainCy : PadCy;
                ex = ccx + Math.Cos(ang) * rad;
                ey = ccy + Math.Sin(ang) * rad * 0.95;
            }
            else { ex = rnd.NextDouble() * DW; ey = rnd.NextDouble() * DH; }
            embers.Add(new Mote(ex, ey, 2.0 + rnd.NextDouble() * 3.6, rnd.NextDouble() * Math.PI * 2, 0.9 + rnd.NextDouble() * 2.4,
                (rnd.NextDouble() - 0.5) * 10, -(12 + rnd.NextDouble() * 30), rnd.Next(5)));
        }
        _embers = embers.ToArray();

        var crosses = new List<Mote>(32);
        for (int i = 0; i < 28; i++)
            crosses.Add(new Mote(rnd.NextDouble() * DW, rnd.NextDouble() * DH, 3.2 + rnd.NextDouble() * 5.2, rnd.NextDouble() * Math.PI * 2, 0.8 + rnd.NextDouble() * 1.9,
                (rnd.NextDouble() - 0.5) * 7, -(2 + rnd.NextDouble() * 6), i % 4));
        _starCrosses = crosses.ToArray();

        var bursts = new List<BurstSpark>(140);
        double[] burstAt = { 0.0, 1.08, 2.45, 3.68 };
        int[] burstN = { 24, 16, 18, 112 };
        for (int bi = 0; bi < burstAt.Length; bi++)
        {
            for (int i = 0; i < burstN[bi]; i++)
            {
                bursts.Add(new BurstSpark(rnd.NextDouble() * Math.PI * 2,
                    140 + rnd.NextDouble() * (bi == 3 ? 430 : 300),
                    burstAt[bi] + rnd.NextDouble() * 0.04,
                    bi == 3 ? 0.42 + rnd.NextDouble() * 0.45 : 0.24 + rnd.NextDouble() * 0.24,
                    0.9 + rnd.NextDouble() * 1.3, rnd.Next(5)));
            }
        }
        _bursts = bursts.ToArray();

        var padBursts = new List<BurstSpark>(40);
        for (int i = 0; i < 38; i++)
            padBursts.Add(new BurstSpark(rnd.NextDouble() * Math.PI * 2,
                52 + rnd.NextDouble() * 118,
                3.68 + rnd.NextDouble() * 0.05,
                0.38 + rnd.NextDouble() * 0.30,
                0.8 + rnd.NextDouble() * 0.9, rnd.Next(5)));
        _padBursts = padBursts.ToArray();

        // ---------- 侧边紧凑验证点（掌纹大小触摸区）资源 ----------
        double ps = PadScale;
        _padGlowWidePen = Pen(Color.FromArgb(0x22, 0x67, 0xE8, 0xF9), 26 / ps);
        _padGlowSoftPen = Pen(Color.FromArgb(0x40, 0x67, 0xE8, 0xF9), 11 / ps);
        _padOutlinePen = Pen(outlineBrush, 2.5 / ps);
        _padRidgePen = Pen(Color.FromArgb(0x40, 0x9F, 0xE8, 0xFF), 1.0 / ps);
        _padRidgeLitPen = Pen(Color.FromArgb(0x72, 0x9F, 0xE8, 0xFF), 1.15 / ps);
        _padHotPen = Pen(Color.FromArgb(0xE0, 0xF2, 0xFD, 0xFF), 1.45 / ps);
        _padLifePen = Pen(Color.FromArgb(0xEE, 0xBF, 0xF3, 0xFF), 2.4 / ps);
        _padHeadPen = Pen(Color.FromArgb(0xE6, 0x9F, 0xF0, 0xE4), 2.2 / ps);
        _padHeartPen = Pen(Color.FromArgb(0xE0, 0xFF, 0x9E, 0xDB), 2.2 / ps);
        _padFatePen = Pen(Color.FromArgb(0xC8, 0x9F, 0xE8, 0xFF), 1.8 / ps);
        _padRingPen = Pen(Color.FromArgb(0xB8, 0x9F, 0xE8, 0xFF), 2.0);
        _padRingDimPen = Pen(Color.FromArgb(0x55, 0x67, 0xE8, 0xF9), 1.3);
        var link = new Pen(SB(Color.FromArgb(0x66, 0x9F, 0xE8, 0xFF)), 1.4) { DashStyle = new DashStyle(new double[] { 5, 6 }, 0) };
        _linkPen = Freeze(link);
        _rayPenCyan = Pen(Color.FromArgb(0x4E, 0x22, 0xD3, 0xEE), 3.0);
        _rayPenViolet = Pen(Color.FromArgb(0x3C, 0x8B, 0x5C, 0xF6), 2.2);
        _pulsePenCyan = Pen(Color.FromArgb(0xB4, 0x67, 0xE8, 0xF9), 1.8);
        _pulsePenMint = Pen(Color.FromArgb(0xC8, 0x9F, 0xF0, 0xE4), 2.2);
        _emberGlowPen = Pen(Color.FromArgb(0x5A, 0x67, 0xE8, 0xF9), 4.0);
        _padBgFill = MakeHaloAbs(new Point(PadCx, PadCy), 196, 196, Color.FromArgb(0x40, 0x22, 0xD3, 0xEE), Color.FromArgb(0x16, 0x8B, 0x5C, 0xF6), Color.FromArgb(0x00, 0x22, 0xD3, 0xEE));
        _padLabelBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xE8, 0xE4, 0xF7, 0xFF)));
        _padLabelZh = Ft("掌纹验证点", FaceZh, 25, _padLabelBrush);
        _padLabelEn = Ft("T O U C H   V E R I F I C A T I O N   P O I N T", FaceMonoBold, 12.5, SB(Color.FromArgb(0xCC, 0x9F, 0xE8, 0xFF)));

        // 颗粒
        for (int g = 0; g < 2; g++) _grain[g] = BuildGrain(960, 540, 20261227 + g * 733);
    }

    public void DrawFrame(DrawingContext dc, double t)
    {
        if (_idle) t = 0.95; // 待机锁定帧：手掌已显现、扫描未开始
        dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, _pxW, _pxH));
        dc.PushTransform(new ScaleTransform(_s, _s));

        DrawBackdrop(dc, t);
        double verified = Pulse(t, 3.68, 0.10);
        double scanActive = Math.Max(Sin01((t - 1.05) / 1.15), Sin01((t - 2.45) / 1.10));
        double done = t >= 3.68 ? EaseOut((t - 3.68) / 0.35) : 0;

        DrawAuroraBackdrop(dc, t, scanActive, done);
        DrawEnergyRays(dc, t, scanActive, done);
        DrawPalmPulses(dc, t, done);
        DrawSpotCone(dc, t);
        DrawStarCrosses(dc, t);
        DrawMotes(dc, t);
        DrawEmbers(dc, t);
        DrawBokeh(dc, t);

        double topY = PCy - 335, botY = PCy + 282;
        double p1 = Clamp01((t - 1.05) / 1.15);
        double p2 = Clamp01((t - 2.45) / 1.10);
        double scanY = -999, scanAlpha = 0;
        if (t >= 1.05 && t <= 2.20) { scanY = topY + (botY - topY) * EaseInOut(p1); scanAlpha = Math.Pow(Math.Sin(Math.PI * p1), 0.35); }
        else if (t >= 2.45 && t <= 3.55) { scanY = topY + (botY - topY) * EaseInOut(p2); scanAlpha = Math.Max(scanAlpha, Math.Pow(Math.Sin(Math.PI * p2), 0.35)); }
        double revealP = t < 1.05 ? 0 : (t < 2.20 ? p1 : 1.0);
        double revealY = topY + (botY - topY) * EaseInOut(revealP) + 18;

        // 主验证区：整体缩至 0.76 倍并置于左侧（白板大屏比例更协调），局部坐标仍沿用原掌心坐标系
        double zoom = 1.035 - 0.035 * EaseOut(Clamp01(t / 1.2)) + 0.018 * verified + 0.006 * scanActive;
        double shake = 2.0 * Pulse(t, 3.68, 0.07);
        double sc = MainScale * zoom;
        var mm = Matrix.Identity;
        mm.ScaleAt(sc, sc, Cx, PCy);
        mm.Translate(MainCx - Cx + shake * Math.Sin(t * 151), MainCy - PCy + shake * Math.Cos(t * 127));
        dc.PushTransform(new MatrixTransform(mm));

        DrawReticle(dc, t, p1, p2, done);
        double appear = EaseOut((t - 0.05) / 0.85);
        DrawHandBody(dc, t, appear, revealY, scanY, scanAlpha, done);
        DrawPalmLines(dc, t, done);
        DrawPalmParticles(dc, t, revealY, done);
        DrawOrbitalSparks(dc, t, done);
        if (scanAlpha > 0.01) DrawScan(dc, scanY, scanAlpha, revealY);
        dc.Pop();

        // 验证闪白 / 扩散环（屏幕坐标）
        DrawVerifiedFx(dc, t);

        // 右侧紧凑掌纹验证点 + 引导连线
        DrawPadLink(dc, t, done);
        DrawSidePad(dc, t, done, scanActive);

        // 固定 HUD / 文字
        DrawHud(dc, t, done);
        DrawTexts(dc, t, done);

        // 全局叠加：颗粒/暗角
        dc.PushOpacity(0.50);
        dc.DrawImage(_grain[(int)Math.Round(t * 30) & 1], new Rect(0, 0, DW, DH));
        dc.Pop();
        dc.DrawRectangle(_vig, null, new Rect(0, 0, DW, DH));
        dc.Pop(); // scale
    }

    // =====================================================================
    //  背景
    // =====================================================================
    private void DrawBackdrop(DrawingContext dc, double t)
    {
        dc.DrawRectangle(_bg, null, new Rect(0, 0, DW, DH));
        dc.DrawEllipse(_bloomCyan, null, new Point(Cx + Math.Sin(t * 0.45) * 140, PCy - 40 + Math.Cos(t * 0.4) * 50), 760, 640);
        dc.DrawEllipse(_bloomViolet, null, new Point(Cx + 430 + Math.Cos(t * 0.35) * 70, PCy + 110 + Math.Sin(t * 0.5) * 50), 620, 540);
        dc.DrawEllipse(_bloomMint, null, new Point(Cx - 470 + Math.Sin(t * 0.4 + 1) * 60, PCy + 170), 520, 430);
    }

    private void DrawAuroraBackdrop(DrawingContext dc, double t, double scanActive, double done)
    {
        // 极光幕帘（缓慢流动的斜向柔光）
        dc.PushOpacity(0.32 + 0.08 * scanActive);
        double bw = DW * 1.35;
        for (int i = 0; i < 3; i++)
        {
            double bx = (i == 0 ? -0.20 : (i == 1 ? -0.06 : 0.05)) * DW + Math.Sin(t * (0.42 + i * 0.11) + i * 1.7) * DW * 0.04;
            double by = (0.02 + i * 0.17) * DH + Math.Cos(t * (0.36 + i * 0.09) + i) * DH * 0.035;
            dc.PushTransform(new TranslateTransform(bx, by));
            dc.PushTransform(new RotateTransform(i == 1 ? 21 : -13 + i * 4, DW * 0.5, DH * 0.3));
            dc.DrawRectangle(_spotCone, null, new Rect(0, 0, bw, DH * (i == 1 ? 0.16 : 0.22)));
            dc.Pop();
            dc.Pop();
        }
        dc.Pop();

        // 细斜线光（缓慢流动）
        dc.PushOpacity(0.35 + 0.25 * done);
        for (int i = 0; i < 7; i++)
        {
            double a = -58 + i * 9;
            dc.PushTransform(new RotateTransform(a, Cx, PCy));
            double y = PCy - 640 + ((t * 46 + i * 167) % 1280);
            dc.DrawLine(_reticlePenDim, new Point(Cx - 900, y), new Point(Cx + 900, y));
            dc.Pop();
        }
        dc.Pop();

        // 底部地面反射冷光
        dc.PushOpacity(0.55 + 0.25 * done);
        dc.DrawEllipse(_zoomGlow, null, new Point(Cx, PCy + 380), 470, 110);
        dc.Pop();
    }

    private void DrawSpotCone(DrawingContext dc, double t)
    {
        dc.PushOpacity(0.45 + 0.15 * Math.Sin(t * 1.3));
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(MainCx - 68, -10), true, true);
            c.LineTo(new Point(MainCx + 68, -10), true, true);
            c.LineTo(new Point(MainCx + 360, DH * 0.64), true, true);
            c.LineTo(new Point(MainCx - 360, DH * 0.64), true, true);
        }
        g.Freeze();
        dc.DrawGeometry(_spotCone, null, g);
        dc.Pop();
    }

    private void DrawReticle(DrawingContext dc, double t, double p1, double p2, double done)
    {
        double inA = EaseOut((t - 0.10) / 0.75);
        if (inA <= 0.01) return;
        dc.PushOpacity(inA);

        // 外刻度环（慢转）
        dc.PushTransform(new RotateTransform(t * 6.0, Cx, PCy));
        dc.DrawGeometry(null, _reticlePen, _reticleGeo);
        dc.Pop();
        dc.DrawEllipse(null, _reticlePenDim, new Point(Cx, PCy), 348, 348);
        dc.DrawEllipse(null, _reticlePenDim, new Point(Cx, PCy), 398, 398);

        // 反向虚线圈
        dc.PushOpacity(0.55);
        dc.PushTransform(new RotateTransform(-t * 11.0, Cx, PCy));
        var dashPen = _reticlePenDim;
        for (int k = 0; k < 4; k++)
        {
            double a0 = k * Math.PI / 2 + 0.18;
            var arc = ArcGeo(Cx, PCy, 398, a0, 1.1);
            dc.DrawGeometry(null, _reticlePen, arc);
        }
        dc.Pop();
        dc.Pop();

        // 进度环：随两次扫描推进，验证后转为薄荷色并闭合
        double prog;
        if (t < 1.05) prog = 0.04 * EaseOut(t / 1.05);
        else if (t < 2.20) prog = 0.04 + 0.46 * EaseInOut(p1);
        else if (t < 2.45) prog = 0.50;
        else if (t < 3.55) prog = 0.50 + 0.40 * EaseInOut(p2);
        else prog = 0.90 + 0.10 * done;
        double sweep = 360 * prog;
        if (sweep > 0.6)
        {
            double a1 = (-90 + t * 2.5) * Math.PI / 180.0;
            double a2 = a1 + sweep * Math.PI / 180.0;
            double R = 312;
            var pStart = new Point(Cx + Math.Cos(a1) * R, PCy + Math.Sin(a1) * R);
            var pEnd = new Point(Cx + Math.Cos(a2) * R, PCy + Math.Sin(a2) * R);
            var ring = new StreamGeometry();
            using (var c = ring.Open())
            {
                c.BeginFigure(pStart, false, false);
                c.ArcTo(pEnd, new Size(R, R), 0, sweep > 180, SweepDirection.Clockwise, true, true);
            }
            ring.Freeze();
            Pen core = done > 0.02 ? Pen(_ringGradDone, 2.6) : Pen(_ringGradBefore, 2.4);
            Pen glow = done > 0.02 ? Pen(Color.FromArgb(0x55, 0x34, 0xD3, 0x99), 9) : _progressGlowPen;
            dc.PushOpacity(0.92);
            dc.DrawGeometry(null, glow, ring);
            dc.DrawGeometry(null, core, ring);
            dc.Pop();
            // 环端光点
            dc.PushOpacity(0.9);
            dc.DrawEllipse(_zoomGlow, null, pEnd, 17, 17);
            dc.DrawEllipse(_sparkBrushes[1], null, pEnd, 2.6, 2.6);
            dc.Pop();
        }

        // 卫星小点
        for (int i = 0; i < 3; i++)
        {
            double ang = t * (0.9 + i * 0.35) + i * 2.1;
            var pt = new Point(Cx + Math.Cos(ang) * 372, PCy + Math.Sin(ang) * 372 * 0.94);
            dc.PushOpacity(0.75);
            dc.DrawEllipse(_zoomGlow, null, pt, 10, 10);
            dc.DrawEllipse(_sparkBrushes[i == 1 ? 2 : 0], null, pt, 2.0, 2.0);
            dc.Pop();
        }
        dc.Pop();
    }

    // =====================================================================
    //  手掌主体 / 脊线 / 掌纹
    // =====================================================================
    private void DrawHandBody(DrawingContext dc, double t, double appear, double revealY, double scanY, double scanAlpha, double done)
    {
        if (appear <= 0.01) return;
        double pulse = 1.0 + 0.012 * Math.Sin(t * 2.2) + 0.02 * done;
        dc.PushOpacity(appear);
        dc.PushTransform(new ScaleTransform(pulse, pulse, Cx, PCy));

        // 手掌内部冷光与底色
        dc.DrawGeometry(_handFill, null, _handGeo);
        dc.PushClip(_handGeo);
        dc.PushOpacity(0.88);
        dc.DrawRectangle(_handFillInner, null, new Rect(Cx - 330, PCy - 360, 680, 720));
        dc.Pop();

        // 掌心脊线：基线（淡）
        dc.PushOpacity(0.85);
        foreach (var ring in RidgeRings()) dc.DrawEllipse(null, _ridgeBasePen, new Point(Cx + 8, PCy + 82), ring.Rx, ring.Ry);
        dc.Pop();

        // 已扫描揭示的脊线（向下渐显）
        if (revealY > PCy - 360)
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, DW, revealY)));
            double litA = 0.9 + 0.35 * done;
            dc.PushOpacity(Math.Min(1, litA));
            foreach (var ring in RidgeRings()) dc.DrawEllipse(null, _ridgeLitPen, new Point(Cx + 8, PCy + 82), ring.Rx, ring.Ry);
            // 指尖螺旋纹
            foreach (var w in _whorls)
            {
                for (int k = 1; k <= 8; k++)
                {
                    double rr = Math.Min(w.R, 5 + k * 4.8);
                    dc.DrawEllipse(null, _ridgeFingerPen, new Point(w.X, w.Y), rr, rr * 0.94);
                }
            }
            dc.Pop();
            if (done > 0.01)
            {
                dc.PushOpacity(done * 0.55);
                var mintPen = Pen(Color.FromArgb(0x88, 0x9F, 0xF0, 0xE4), 1.2);
                foreach (var ring in RidgeRings()) dc.DrawEllipse(null, mintPen, new Point(Cx + 8, PCy + 82), ring.Rx, ring.Ry);
                dc.Pop();
            }
            dc.Pop();
        }

        // 扫描带高亮（仅扫描进行时）
        if (scanAlpha > 0.01 && scanY > PCy - 360 && scanY < PCy + 330)
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, scanY - 34, DW, 68)));
            dc.PushOpacity(scanAlpha);
            foreach (var ring in RidgeRings()) dc.DrawEllipse(null, _ridgeHotPen, new Point(Cx + 8, PCy + 82), ring.Rx, ring.Ry);
            foreach (var w in _whorls)
                for (int k = 1; k <= 8; k++) dc.DrawEllipse(null, _ridgeHotPen, new Point(w.X, w.Y), Math.Min(w.R, 5 + k * 4.8), Math.Min(w.R, 5 + k * 4.8) * 0.94);
            dc.Pop();
            dc.Pop();
        }
        dc.Pop(); // clip hand
        dc.Pop(); // transform

        // 轮廓与辉光
        double boost = 1.0 + 0.9 * Pulse(t, 3.68, 0.12) + 0.35 * scanAlpha;
        dc.PushOpacity(Math.Min(1, appear * (0.72 + 0.28 * boost)));
        dc.DrawGeometry(null, _handGlowWide, _handGeo);
        dc.DrawGeometry(null, _handGlowSoft, _handGeo);
        dc.DrawGeometry(null, _handOutline, _handGeo);
        dc.Pop();
        dc.Pop();
    }

    private readonly List<(double Rx, double Ry)> _ridges = BuildRidges();
    private static List<(double Rx, double Ry)> BuildRidges()
    {
        var list = new List<(double, double)>(46);
        for (double r = 10; r <= 380; r += 7.4)
            list.Add((r * 1.04, r * 0.86));
        return list;
    }
    private IReadOnlyList<(double Rx, double Ry)> RidgeRings() => _ridges;

    private void DrawPalmLines(DrawingContext dc, double t, double done)
    {
        // 掌纹主线的描绘进度（0.55–1.55s）
        double total = Clamp01((t - 0.55) / 1.05);
        if (total <= 0.002) return;
        dc.PushClip(_handGeo);
        DrawCurve(dc, _heart, _heartCum, EaseInOut(Clamp01((total - 0.05) / 0.85)), _heartGlow, _heartPen, done);
        DrawCurve(dc, _head, _headCum, EaseInOut(Clamp01((total - 0.16) / 0.84)), _headGlow, _headPen, done);
        DrawCurve(dc, _life, _lifeCum, EaseInOut(Clamp01((total - 0.0) / 0.92)), _lifeGlow, _lifePen, done);
        DrawCurve(dc, _fate, _fateCum, EaseInOut(Clamp01((total - 0.28) / 0.72)), _fateGlow, _fatePen, done);
        dc.Pop();
    }

    private void DrawCurve(DrawingContext dc, Point[] pts, double[] cum, double frac, Pen glow, Pen core, double done)
    {
        if (frac <= 0.002) return;
        double total = cum[^1];
        var geo = PartialPolyline(pts, cum, 0, total * frac);
        dc.PushOpacity(Math.Min(1, 0.85 + 0.3 * done));
        dc.DrawGeometry(null, glow, geo);
        dc.DrawGeometry(null, core, geo);
        dc.Pop();
        // 生长端点光点
        if (frac < 0.999)
        {
            double head = total * frac;
            Point hp = PointAt(pts, cum, head);
            dc.PushOpacity(0.9);
            dc.DrawEllipse(_starGlow, null, hp, 13, 13);
            dc.DrawEllipse(_sparkBrushes[1], null, hp, 2.2, 2.2);
            dc.Pop();
        }
    }

    // =====================================================================
    //  粒子
    // =====================================================================
    private void DrawPalmParticles(DrawingContext dc, double t, double revealY, double done)
    {
        double verifyBoost = done;
        for (int i = 0; i < _palmParts.Length; i++)
        {
            var p = _palmParts[i];
            double q = (t - p.Delay) / p.Dur;
            if (q <= 0)
            {
                // 尚未出发：起点微光（营造远处的星点云）
                if (t > 0.03)
                {
                    double pre = 0.30 * (0.5 + 0.5 * Math.Sin(t * p.TwSpeed + p.Phase));
                    dc.PushOpacity(pre * 0.55);
                    dc.DrawEllipse(_sparkBrushes[p.Bucket], null, new Point(p.Sx, p.Sy), p.Size * 0.55, p.Size * 0.55);
                    dc.Pop();
                }
                continue;
            }
            double e = q >= 1 ? 1 : 1 - Math.Pow(1 - q, 3);
            // 运动轨迹（贝塞尔弧：从起点向目标旋转靠近）
            double midAng = Math.Atan2(p.Ty - p.Sy, p.Tx - p.Sx) + 0.55;
            double mx = (p.Sx + p.Tx) * 0.5 + Math.Cos(midAng) * 90, my = (p.Sy + p.Ty) * 0.5 + Math.Sin(midAng) * 90;
            double ix, iy;
            if (q >= 1)
            {
                double dr = p.Drift * Math.Sin(t * 0.9 + p.Phase);
                ix = p.Tx + dr;
                iy = p.Ty + p.Drift * 0.6 * Math.Cos(t * 1.1 + p.Phase * 1.3);
            }
            else
            {
                double u = 1 - e;
                ix = u * u * p.Sx + 2 * u * e * mx + e * e * p.Tx;
                iy = u * u * p.Sy + 2 * u * e * my + e * e * p.Ty;
            }
            // 被扫描揭示的粒子更亮
            double lit = (iy <= revealY ? 1.0 : 0.45);
            double tw = 0.62 + 0.38 * (0.5 + 0.5 * Math.Sin(t * p.TwSpeed + p.Phase));
            double alpha = Math.Min(1, (q < 1 ? 0.95 : 0.72) * tw * lit + 0.18 * verifyBoost);
            if (alpha <= 0.015) continue;

            if (q < 1)
            {
                // 流光拖尾
                double qp = Math.Max(0, q - 0.07);
                double ep = 1 - Math.Pow(1 - qp, 3);
                double up = 1 - ep;
                double px = up * up * p.Sx + 2 * up * ep * mx + ep * ep * p.Tx;
                double py = up * up * p.Sy + 2 * up * ep * my + ep * ep * p.Ty;
                dc.PushOpacity(alpha * 0.5);
                dc.DrawLine(_sparkPens[p.Bucket], new Point(px, py), new Point(ix, iy));
                dc.Pop();
            }
            dc.PushOpacity(alpha);
            double sz = p.Size * (0.75 + 0.35 * tw + 0.25 * verifyBoost);
            dc.DrawEllipse(_sparkBrushes[p.Bucket], null, new Point(ix, iy), sz, sz);
            if (i % 9 == 0)
            {
                dc.PushOpacity(0.55);
                dc.DrawEllipse(_starGlow, null, new Point(ix, iy), sz * 4.6, sz * 4.6);
                dc.Pop();
            }
            dc.Pop();
        }
    }

    private void DrawOrbitalSparks(DrawingContext dc, double t, double done)
    {
        // 验证成功后的扩散火花 & 常规环绕星屑
        for (int i = 0; i < _bursts.Length; i++)
        {
            var s = _bursts[i];
            double local = (t - s.Delay) / s.Life;
            if (local <= 0 || local >= 1) continue;
            double q = 1 - Math.Pow(1 - local, 2.4);
            double r1 = 120 + s.Dist * q;
            double r2 = Math.Max(95, r1 - 30 * (0.5 + 0.5 * q) * (1 - local * 0.5));
            var p1 = new Point(Cx + Math.Cos(s.Angle) * r1, PCy + Math.Sin(s.Angle) * r1 * 0.94);
            var p2 = new Point(Cx + Math.Cos(s.Angle) * r2, PCy + Math.Sin(s.Angle) * r2 * 0.94);
            double a = Math.Pow(1 - local, 1.5) * (s.Delay >= 3.6 ? 0.95 : 0.65);
            dc.PushOpacity(a);
            dc.PushOpacity(0.45);
            dc.DrawLine(_scanLineGlow, p2, p1);
            dc.Pop();
            dc.DrawLine(_sparkPens[s.Bucket], p2, p1);
            dc.Pop();
        }
        // 右侧紧凑验证点同步验证火花
        for (int i = 0; i < _padBursts.Length; i++)
        {
            var s = _padBursts[i];
            double local = (t - s.Delay) / s.Life;
            if (local <= 0 || local >= 1) continue;
            double q = 1 - Math.Pow(1 - local, 2.2);
            double r1 = 24 + s.Dist * q;
            double r2 = Math.Max(12, r1 - 16 * (0.5 + 0.5 * q) * (1 - local * 0.5));
            var p1 = new Point(PadCx + Math.Cos(s.Angle) * r1, PadCy + Math.Sin(s.Angle) * r1);
            var p2 = new Point(PadCx + Math.Cos(s.Angle) * r2, PadCy + Math.Sin(s.Angle) * r2);
            dc.PushOpacity(Math.Pow(1 - local, 1.4) * 0.95);
            dc.DrawLine(_sparkPens[s.Bucket], p2, p1);
            dc.Pop();
        }
        // 持续轻飘的星屑环绕（前后景深）
        int n = 34;
        for (int i = 0; i < n; i++)
        {
            double baseAng = i * Math.PI * 2 / n;
            double orbit = baseAng + t * (0.20 + (i % 5) * 0.04) * (i % 2 == 0 ? 1 : -1);
            double rad = 300 + (i * 73 % 150);
            double depth = Math.Sin(orbit + i);
            double x = Cx + Math.Cos(orbit) * rad, y = PCy + depth * rad * 0.5;
            double tw = 0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(t * (1.5 + (i % 7) * 0.23) + i));
            double a = tw * (0.35 + 0.4 * (0.5 + 0.5 * depth));
            dc.PushOpacity(Math.Min(1, a));
            dc.DrawEllipse(_sparkBrushes[i % 5], null, new Point(x, y), 1.4 + (i % 3) * 0.55, 1.4 + (i % 3) * 0.55);
            if (i % 8 == 0 && t > 0.6)
            {
                double gs = 5.5 + 2.5 * tw;
                dc.PushOpacity(0.7);
                dc.DrawLine(_sparkPens[1], new Point(x - gs, y), new Point(x + gs, y));
                dc.DrawLine(_sparkPens[1], new Point(x, y - gs), new Point(x, y + gs));
                dc.Pop();
            }
            dc.Pop();
        }
    }

    private void DrawScan(DrawingContext dc, double y, double alpha, double revealY)
    {
        double xL = Cx - 330, xR = Cx + 300;
        // 手掌内扫描带
        dc.PushClip(_handGeo);
        dc.PushOpacity(alpha * 0.86);
        dc.DrawRectangle(_scanBand, null, new Rect(Cx - 360, y - 36, 720, 72));
        dc.Pop();
        dc.Pop();
        // 扫描线
        dc.PushOpacity(alpha);
        dc.DrawLine(_scanLineGlow, new Point(xL - 55, y), new Point(xR + 55, y));
        dc.DrawLine(_scanLinePen, new Point(xL, y), new Point(xR, y));
        dc.PushOpacity(0.9);
        dc.DrawEllipse(_zoomGlow, null, new Point(xL, y), 16, 16);
        dc.DrawEllipse(_starGlow, null, new Point(xR, y), 16, 16);
        dc.Pop();
        // 两侧刻度亮点
        for (int k = 0; k < 5; k++)
        {
            dc.DrawEllipse(_sparkBrushes[k % 3], null, new Point(xL - 20 - k * 12, y + Math.Sin(k * 1.7) * 5), 1.5, 1.5);
            dc.DrawEllipse(_sparkBrushes[k % 3], null, new Point(xR + 20 + k * 12, y + Math.Cos(k * 1.3) * 5), 1.5, 1.5);
        }
        dc.Pop();
    }

    private void DrawVerifiedFx(DrawingContext dc, double t)
    {
        double q = Clamp01((t - 3.68) / 0.52);
        if (q < 1)
        {
            double e = EaseOut(q);
            double r = MainScale * (150 + 305 * e);
            dc.PushOpacity((1 - q) * 0.9);
            dc.DrawEllipse(null, Pen(Color.FromArgb(0xAA, 0x9F, 0xF0, 0xE4), 2.6), new Point(MainCx, MainCy), r, r * 0.96);
            dc.Pop();
            dc.PushOpacity((1 - q) * 0.45);
            dc.DrawEllipse(null, Pen(Color.FromArgb(0x66, 0x67, 0xE8, 0xF9), 7), new Point(MainCx, MainCy), r * 0.9, r * 0.86);
            dc.Pop();
        }
        double pq = Clamp01((t - 3.68) / 0.46);
        if (pq > 0 && pq < 1)
        {
            double pe = EaseOut(pq);
            double pr = 92 + 74 * pe;
            dc.PushOpacity((1 - pq) * 0.85);
            dc.DrawEllipse(null, _pulsePenMint, new Point(PadCx, PadCy), pr, pr);
            dc.Pop();
        }
        double glow = Pulse(t, 3.68, 0.10);
        if (glow > 0.02)
        {
            dc.PushOpacity(Math.Min(0.75, glow * 0.75));
            dc.DrawEllipse(_zoomGlow, null, new Point(MainCx, MainCy), 420, 450);
            dc.Pop();
            dc.PushOpacity(Math.Min(0.26, glow * 0.36));
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, DW, DH));
            dc.Pop();
            // 侧边验证点同步薄荷光脉冲
            dc.PushOpacity(Math.Min(0.7, glow * 0.7));
            dc.DrawEllipse(_zoomGlow, null, new Point(PadCx, PadCy), 230, 230);
            dc.Pop();
        }
        double v = EaseOut((t - 3.68) / 0.30);
        if (v > 0.01)
        {
            double bx = Cx - _statusOk.Width / 2 - 28, by = 932;
            dc.PushOpacity(v);
            dc.PushOpacity(0.55);
            dc.DrawEllipse(_zoomGlow, null, new Point(bx, by), 34, 34);
            dc.Pop();
            dc.DrawEllipse(null, Pen(Color.FromArgb(0xE8, 0x9F, 0xF0, 0xE4), 2.0), new Point(bx, by), 17, 17);
            dc.DrawLine(Pen(Color.FromArgb(0xF0, 0xDF, 0xFF, 0xF2), 2.8), new Point(bx - 8, by), new Point(bx - 2, by + 6));
            dc.DrawLine(Pen(Color.FromArgb(0xF0, 0xDF, 0xFF, 0xF2), 2.8), new Point(bx - 2, by + 6), new Point(bx + 9, by - 6));
            dc.Pop();
        }
    }

    private void DrawEnergyRays(DrawingContext dc, double t, double scanActive, double done)
    {
        // 主验证区背后旋转的体积光束
        double a0 = EaseOut((t - 0.10) / 0.9);
        if (a0 <= 0.01) return;
        dc.PushOpacity(a0 * (0.34 + 0.22 * scanActive + 0.14 * done));
        for (int i = 0; i < 16; i++)
        {
            double ang = i * Math.PI * 2 / 16 + t * 0.15 * (i % 2 == 0 ? 1 : -0.7);
            double len = (i % 3 == 0 ? 500 : 390) + 42 * Math.Sin(t * 1.4 + i * 1.3);
            var p0 = new Point(MainCx + Math.Cos(ang) * 110, MainCy + Math.Sin(ang) * 110);
            var p1 = new Point(MainCx + Math.Cos(ang) * len, MainCy + Math.Sin(ang) * len);
            dc.DrawLine(i % 3 == 0 ? _rayPenCyan : _rayPenViolet, p0, p1);
        }
        dc.Pop();
    }

    private void DrawPalmPulses(DrawingContext dc, double t, double done)
    {
        // 环绕主验证区的周期性呼吸能量涟漪 + 验证成功双涟漪
        double a0 = EaseOut((t - 0.25) / 0.7);
        if (a0 <= 0.01) return;
        for (int k = 0; k < 3; k++)
        {
            double ph = (t * 0.42 + k / 3.0) % 1.0;
            double r = 150 + 290 * EaseOut(ph);
            double a = (1 - ph) * (1 - ph) * 0.5 * a0;
            dc.PushOpacity(a);
            dc.DrawEllipse(null, k == 1 ? _pulsePenMint : _pulsePenCyan, new Point(MainCx, MainCy), r, r * 0.95);
            dc.Pop();
        }
        if (done > 0.01)
        {
            for (int k = 0; k < 2; k++)
            {
                double q = Clamp01((t - 3.68 - k * 0.16) / 0.62);
                if (q <= 0 || q >= 1) continue;
                double r = 200 + 500 * EaseOut(q);
                dc.PushOpacity((1 - q) * 0.8 * done);
                dc.DrawEllipse(null, k == 0 ? _pulsePenMint : _pulsePenCyan, new Point(MainCx, MainCy), r, r * 0.95);
                dc.Pop();
            }
        }
    }

    private void DrawStarCrosses(DrawingContext dc, double t)
    {
        // 全屏闪烁十字星芒粒子
        double a0 = EaseOut((t - 0.18) / 0.8);
        if (a0 <= 0.01) return;
        for (int i = 0; i < _starCrosses.Length; i++)
        {
            var s = _starCrosses[i];
            double x = (s.X + s.Vx * t) % DW; if (x < 0) x += DW;
            double y = (s.Y + s.Vy * t) % DH; if (y < 0) y += DH;
            double tw = Math.Pow(0.5 + 0.5 * Math.Sin(t * s.Speed * 2.1 + s.Phase), 2.0);
            if (tw < 0.06) continue;
            double gs = s.R * (0.5 + 1.4 * tw);
            dc.PushOpacity(a0 * tw * (i % 3 == 0 ? 0.88 : 0.62));
            if (i % 3 == 0)
            {
                dc.PushOpacity(0.55);
                dc.DrawEllipse(_zoomGlow, null, new Point(x, y), gs * 3.2, gs * 3.2);
                dc.Pop();
                dc.DrawLine(_sparkPens[1], new Point(x - gs * 2.0, y), new Point(x + gs * 2.0, y));
                dc.DrawLine(_sparkPens[1], new Point(x, y - gs * 2.0), new Point(x, y + gs * 2.0));
                dc.DrawLine(_sparkPens[4], new Point(x - gs, y - gs), new Point(x + gs, y + gs));
                dc.DrawLine(_sparkPens[4], new Point(x - gs, y + gs), new Point(x + gs, y - gs));
            }
            else
            {
                dc.DrawLine(_sparkPens[0], new Point(x - gs, y), new Point(x + gs, y));
                dc.DrawLine(_sparkPens[0], new Point(x, y - gs), new Point(x, y + gs));
            }
            dc.DrawEllipse(_sparkBrushes[0], null, new Point(x, y), 1.9, 1.9);
            dc.Pop();
        }
    }

    private void DrawEmbers(DrawingContext dc, double t)
    {
        // 上升发光余烬（带拖尾与光晕），环绕主验证区与侧边验证点
        double a0 = EaseOut((t - 0.15) / 0.75);
        if (a0 <= 0.01) return;
        for (int i = 0; i < _embers.Length; i++)
        {
            var e = _embers[i];
            double x = (e.X + e.Vx * t + Math.Sin(t * 0.9 + e.Phase) * 16) % DW; if (x < 0) x += DW;
            double y = (e.Y + e.Vy * t) % DH; if (y < 0) y += DH;
            double tw = 0.30 + 0.70 * (0.5 + 0.5 * Math.Sin(t * e.Speed * 1.7 + e.Phase));
            var head = new Point(x, y);
            var tail = new Point(x - e.Vx * 0.95, y - e.Vy * 0.95);
            dc.PushOpacity(a0 * tw * 0.9);
            dc.PushOpacity(0.55);
            dc.DrawLine(_emberGlowPen, tail, head);
            dc.Pop();
            dc.PushOpacity(0.75);
            dc.DrawLine(_sparkPens[e.Bucket], tail, head);
            dc.Pop();
            dc.DrawEllipse(_zoomGlow, null, head, e.R * 2.3, e.R * 2.3);
            dc.DrawEllipse(_sparkBrushes[e.Bucket], null, head, e.R * 0.62, e.R * 0.62);
            dc.Pop();
        }
    }

    private void DrawMotes(DrawingContext dc, double t)
    {
        double inA = EaseOut((t - 0.05) / 0.55);
        if (inA <= 0.01) return;
        for (int i = 0; i < _motes.Length; i++)
        {
            var m = _motes[i];
            double x = (m.X + m.Vx * t) % DW; if (x < 0) x += DW;
            double y = (m.Y + m.Vy * t) % DH; if (y < 0) y += DH;
            double tw = 0.35 + 0.65 * (0.5 + 0.5 * Math.Sin(t * m.Speed * 1.2 + m.Phase));
            double a = inA * tw * 0.72;
            dc.PushOpacity(a);
            dc.DrawEllipse(_sparkBrushes[m.Bucket], null, new Point(x, y), m.R, m.R);
            if (i % 11 == 0)
            {
                double gs = 3.5 + 3.0 * tw;
                dc.PushOpacity(0.6);
                dc.DrawLine(_sparkPens[1], new Point(x - gs, y), new Point(x + gs, y));
                dc.DrawLine(_sparkPens[1], new Point(x, y - gs), new Point(x, y + gs));
                dc.Pop();
            }
            dc.Pop();
        }
    }

    private void DrawBokeh(DrawingContext dc, double t)
    {
        double inA = EaseOut((t - 0.10) / 0.8);
        if (inA <= 0.01) return;
        for (int i = 0; i < _bokeh.Length; i++)
        {
            var b = _bokeh[i];
            double x = (b.X + b.Vx * t) % DW; if (x < 0) x += DW;
            double y = (b.Y + b.Vy * t) % DH; if (y < 0) y += DH;
            double tw = 0.45 + 0.55 * (0.5 + 0.5 * Math.Sin(t * b.Speed + b.Phase));
            dc.PushOpacity(inA * tw * 0.36);
            Brush halo = b.Bucket == 0 ? _bloomCyan : (b.Bucket == 1 ? _bloomMint : (b.Bucket == 2 ? _bloomViolet : _zoomGlow));
            dc.DrawEllipse(halo, null, new Point(x, y), b.R, b.R);
            dc.Pop();
        }
    }

    // =====================================================================
    //  侧边紧凑掌纹验证点（掌纹大小触控区，白板大屏易操作）
    // =====================================================================
    private void DrawPadLink(DrawingContext dc, double t, double done)
    {
        double a = EaseOut((t - 0.42) / 0.78);
        if (a <= 0.01) return;
        double x0 = MainCx + 252, x1 = PadCx - 206, y = PadCy;
        dc.PushOpacity(a * 0.78);
        dc.DrawLine(_linkPen, new Point(x0, y), new Point(x1, y));
        // 流动数据光点（从主识别区流向侧边验证点）
        double ph = (t * 0.55) % 1.0;
        double px = x0 + (x1 - x0) * ph;
        dc.PushOpacity(Math.Sin(Math.PI * ph) * 0.9);
        dc.DrawEllipse(_zoomGlow, null, new Point(px, y), 15, 15);
        dc.DrawEllipse(_sparkBrushes[1], null, new Point(px, y), 2.3, 2.3);
        dc.Pop();
        // 指向验证点的双箭头
        dc.PushOpacity(0.55 + 0.35 * Math.Sin(t * 3.0));
        var cp = Pen(Color.FromArgb(0xCC, 0x9F, 0xE8, 0xFF), 1.8);
        dc.DrawLine(cp, new Point(x1 - 18, y - 7), new Point(x1 - 9, y));
        dc.DrawLine(cp, new Point(x1 - 18, y + 7), new Point(x1 - 9, y));
        dc.DrawLine(cp, new Point(x1 - 31, y - 7), new Point(x1 - 22, y));
        dc.DrawLine(cp, new Point(x1 - 31, y + 7), new Point(x1 - 22, y));
        dc.Pop();
        dc.Pop();
    }

    private void DrawSidePad(DrawingContext dc, double t, double done, double scanActive)
    {
        double inA = EaseOut((t - 0.28) / 0.78);
        if (inA <= 0.01) return;
        var center = new Point(PadCx, PadCy);
        double breath = 0.86 + 0.14 * Math.Sin(t * 2.3 + 0.4);
        double doneBoost = 1 + 0.35 * done;

        // 光晕底 + 可触摸区高亮
        dc.PushOpacity(inA * breath * (0.80 + 0.25 * done + 0.12 * scanActive));
        dc.DrawEllipse(_padBgFill, null, center, 190, 190);
        dc.Pop();

        // 扩散脉冲环（持续呼吸，提示可触摸）
        dc.PushOpacity(inA);
        for (int k = 0; k < 3; k++)
        {
            double ph = (t * 0.46 + k * 0.333) % 1.0;
            double r = 118 + ph * 76;
            double a = (1 - ph) * 0.62 * (0.8 + 0.4 * done);
            dc.PushOpacity(a);
            dc.DrawEllipse(null, done > 0.4 ? _padRingPen : _padRingPen, center, r, r);
            dc.Pop();
        }
        dc.Pop();

        // 静态外环 + 刻度短线 + 慢转分段弧
        dc.PushOpacity(inA * 0.95);
        dc.DrawEllipse(null, _padRingDimPen, center, 160, 160);
        dc.DrawEllipse(null, _padRingDimPen, center, 178, 178);
        dc.PushTransform(new RotateTransform(t * 16.0, PadCx, PadCy));
        for (int k = 0; k < 4; k++) dc.DrawGeometry(null, _padRingPen, ArcGeo(PadCx, PadCy, 196, k * Math.PI / 2 + 0.16, 1.02));
        dc.Pop();
        dc.PushTransform(new RotateTransform(-t * 10.0, PadCx, PadCy));
        for (int i = 0; i < 24; i++)
        {
            double a = i * Math.PI * 2 / 24;
            double r0 = 166, r1 = i % 3 == 0 ? 174 : 170;
            dc.DrawLine(_padRingDimPen, new Point(PadCx + Math.Cos(a) * r0, PadCy + Math.Sin(a) * r0), new Point(PadCx + Math.Cos(a) * r1, PadCy + Math.Sin(a) * r1));
        }
        dc.Pop();
        dc.Pop();

        // 迷你掌纹（与主验证区同源几何，0.37 倍：约手掌实际大小的触控点）
        dc.PushOpacity(inA * (0.95 + 0.05 * done));
        var pm = Matrix.Identity;
        pm.ScaleAt(PadScale, PadScale, Cx, PCy);
        pm.Translate(PadCx - Cx + Math.Sin(t * 1.4) * 1.2, PadCy - PCy + Math.Cos(t * 1.1) * 1.6);
        dc.PushTransform(new MatrixTransform(pm));
        dc.DrawGeometry(_handFill, null, _handGeo);
        dc.PushOpacity(0.85 + 0.3 * done);
        dc.DrawGeometry(null, _padGlowWidePen, _handGeo);
        dc.DrawGeometry(null, _padGlowSoftPen, _handGeo);
        dc.DrawGeometry(null, _padOutlinePen, _handGeo);
        dc.Pop();
        dc.PushClip(_handGeo);
        foreach (var ring in _ridges) dc.DrawEllipse(null, _padRidgePen, new Point(Cx + 8, PCy + 82), ring.Rx, ring.Ry);
        foreach (var w in _whorls)
            for (int k = 1; k <= 7; k++)
            {
                double rr = Math.Min(w.R, 5 + k * 4.8);
                dc.DrawEllipse(null, _padRidgePen, new Point(w.X, w.Y), rr, rr * 0.94);
            }
        dc.DrawGeometry(null, _padHeadPen, FullPolyline(_head, _headCum));
        dc.DrawGeometry(null, _padHeartPen, FullPolyline(_heart, _heartCum));
        dc.DrawGeometry(null, _padLifePen, FullPolyline(_life, _lifeCum));
        dc.DrawGeometry(null, _padFatePen, FullPolyline(_fate, _fateCum));
        if (done > 0.05)
        {
            dc.PushOpacity(done * 0.65);
            foreach (var ring in _ridges) dc.DrawEllipse(null, _padHotPen, new Point(Cx + 8, PCy + 82), ring.Rx, ring.Ry);
            dc.Pop();
        }
        dc.Pop();
        dc.Pop();

        // 中心触摸提示点（呼吸光环，标示“点这里”）
        double tl = 0.55 + 0.45 * Math.Sin(t * 3.0);
        dc.PushOpacity(inA * (0.55 + 0.35 * tl));
        dc.DrawEllipse(null, Pen(Color.FromArgb(0xCC, 0x9F, 0xE8, 0xFF), 1.6), new Point(PadCx, PadCy + 112), 7 + 2.5 * tl, 7 + 2.5 * tl);
        dc.DrawEllipse(_sparkBrushes[1], null, new Point(PadCx, PadCy + 112), 2.2, 2.2);
        dc.Pop();

        // 标签
        double la = EaseOut((t - 0.55) / 0.62);
        if (la > 0.01)
        {
            dc.PushOpacity(la * 0.96);
            dc.DrawText(_padLabelZh, new Point(PadCx - _padLabelZh.Width / 2, 660));
            dc.DrawText(_padLabelEn, new Point(PadCx - _padLabelEn.Width / 2, 700));
            double lineW = 46 * EaseOut((t - 0.65) / 0.5);
            dc.DrawLine(_leaderPen, new Point(PadCx - 92 - lineW, 676), new Point(PadCx - 92, 676));
            dc.DrawLine(_leaderPen, new Point(PadCx + 92, 676), new Point(PadCx + 92 + lineW, 676));
            dc.Pop();
        }
    }

    private static Geometry FullPolyline(Point[] pts, double[] cum) => PartialPolyline(pts, cum, 0, cum[^1]);

    // =====================================================================
    //  HUD / 文本
    // =====================================================================
    private void DrawHud(DrawingContext dc, double t, double done)
    {
        double a = EaseOut((t - 0.15) / 0.65);
        if (a <= 0.01) return;
        dc.PushOpacity(a);
        double m = 46, l = 40;
        dc.DrawLine(_bracketPen, new Point(m, m + l), new Point(m, m)); dc.DrawLine(_bracketPen, new Point(m, m), new Point(m + l, m));
        dc.DrawLine(_bracketPen, new Point(DW - m - l, m), new Point(DW - m, m)); dc.DrawLine(_bracketPen, new Point(DW - m, m), new Point(DW - m, m + l));
        dc.DrawLine(_bracketPen, new Point(m, DH - m - l), new Point(m, DH - m)); dc.DrawLine(_bracketPen, new Point(m, DH - m), new Point(m + l, DH - m));
        dc.DrawLine(_bracketPen, new Point(DW - m - l, DH - m), new Point(DW - m, DH - m)); dc.DrawLine(_bracketPen, new Point(DW - m, DH - m), new Point(DW - m, DH - m - l));
        dc.DrawLine(_leaderPen, new Point(m + l + 16, m), new Point(DW * 0.40, m));
        dc.DrawLine(_leaderPen, new Point(DW * 0.60, m), new Point(DW - m - l - 16, m));
        dc.DrawLine(_leaderPen, new Point(m + l + 16, DH - m), new Point(DW * 0.40, DH - m));
        dc.DrawLine(_leaderPen, new Point(DW * 0.60, DH - m), new Point(DW - m - l - 16, DH - m));
        for (int i = 0; i < 22; i++)
        {
            double x = 240 + i * 66;
            if (x > DW - 240) break;
            dc.DrawLine(i % 4 == 0 ? _reticlePen : _reticlePenDim, new Point(x, m), new Point(x, m + (i % 4 == 0 ? 10 : 5)));
            dc.DrawLine(_reticlePenDim, new Point(x, DH - m), new Point(x, DH - m - 5));
        }
        dc.DrawText(_hudTl, new Point(m + 6, 64));
        dc.DrawText(_hudTr, new Point(DW - m - 6 - _hudTr.Width, 65));
        dc.Pop();

        // 左右数据读数（避开左侧主验证区与右侧紧凑验证点）
        double sideA = EaseOut((t - 0.55) / 0.6);
        if (sideA > 0.01)
        {
            dc.PushOpacity(sideA * 0.9);
            double lx = 104, lw = 196, rx = 1862, rw = 150;
            double y0 = 352, lh = 34;
            dc.DrawLine(_leaderPen, new Point(lx - 22, y0 - 10), new Point(lx + lw, y0 - 10));
            dc.DrawLine(_leaderPen, new Point(rx - rw, y0 - 10), new Point(rx + 22, y0 - 10));
            string[] leftVals = { "ACTIVE", "8,192 PTS", "IR / DEPTH", "AES-256" };
            for (int i = 0; i < _sideLeft.Length; i++)
            {
                double y = y0 + i * lh;
                dc.DrawText(_sideLeft[i], new Point(lx, y));
                var vf = Ft(leftVals[i], FaceMonoBold, 13, i == 0 && t >= 3.68 ? _statusOkBrush : _hudBrush);
                dc.DrawText(vf, new Point(lx + lw - vf.Width, y));
                dc.DrawLine(_leaderPen, new Point(lx, y + 21), new Point(lx + lw, y + 21));
            }
            for (int i = 0; i < _sideRight.Length; i++)
            {
                double y = y0 + i * lh;
                dc.DrawText(_sideRight[i], new Point(rx - _sideRight[i].Width, y));
                dc.DrawLine(_leaderPen, new Point(rx - rw, y + 21), new Point(rx, y + 21));
            }
            // 主验证区与侧边验证点的引导线
            dc.DrawLine(_leaderPen, new Point(lx + lw, y0 + 48), new Point(MainCx - 250, MainCy + 6));
            dc.DrawLine(_leaderPen, new Point(rx - rw, y0 + 48), new Point(PadCx + 205, PadCy - 6));
            dc.DrawEllipse(_sparkBrushes[0], null, new Point(MainCx - 250, MainCy + 6), 2.2, 2.2);
            dc.DrawEllipse(_sparkBrushes[0], null, new Point(PadCx + 205, PadCy - 6), 2.2, 2.2);
            dc.Pop();
        }
    }

    private void DrawTexts(DrawingContext dc, double t, double done)
    {
        double ta = EaseOut((t - 0.30) / 0.75);
        if (ta > 0.01)
        {
            // 标题艺术字：发光 + 渐变 + 扫光
            dc.PushOpacity(ta);
            dc.PushOpacity(0.65 + 0.25 * Math.Sin(t * 2.0));
            dc.DrawGeometry(null, _titleGlowCyan, _titleGeo);
            dc.Pop();
            dc.DrawGeometry(_titleGrad, null, _titleGeo);
            double sq = (t - 0.72) / 0.6;
            if (sq > 0 && sq < 1)
            {
                double bx = 690 - 60 + EaseInOut(sq) * 600;
                dc.PushClip(new RectangleGeometry(new Rect(bx, 812, 52, 76)));
                dc.PushOpacity(0.6 * Math.Sin(Math.PI * sq));
                dc.DrawGeometry(_titleSheen, null, _titleGeo);
                dc.Pop();
                dc.Pop();
            }
            dc.Pop();
            dc.PushOpacity(ta * 0.85);
            dc.DrawText(_titleEn, new Point(Cx - _titleEn.Width / 2, 884));
            dc.Pop();
        }

        // 动态状态文字
        FormattedText ft;
        if (_idle) { ft = _statusIdle; }
        else if (t < 0.85) { ft = _statusA; }
        else if (t < 1.08) { ft = _statusB; }
        else if (t < 2.45) { ft = _statusC; }
        else if (t < 3.55) { ft = _statusD; }
        else if (t < 3.68) { ft = Ft("VERIFYING IDENTITY ...", FaceMonoBold, 16, SB(Color.FromArgb(0xE8, 0xDF, 0xF6, 0xFF))); }
        else { ft = _statusOk; }
        double sa = EaseOut((t - 0.45) / 0.5);
        if (sa > 0.01)
        {
            double jitter = (t < 0.95) ? (Hash((int)(t * 30), 11) * 2 - 1) * 2.0 : 0;
            dc.PushOpacity(sa);
            double x = Cx - ft.Width / 2 + (t >= 3.68 ? 10 : 0);
            dc.DrawText(ft, new Point(x + jitter, 922));
            if (t >= 3.68)
            {
                // 状态前方微光点
                dc.PushOpacity(0.6 + 0.4 * Math.Sin(t * 5));
                dc.DrawEllipse(_zoomGlow, null, new Point(x - 18, 932), 16, 16);
                dc.DrawEllipse(_sparkBrushes[2], null, new Point(x - 18, 932), 2.4, 2.4);
                dc.Pop();
            }
            dc.Pop();
        }

        // 扫描阶段右下角实时扫描百分比
        if (t >= 1.05 && t < 3.68)
        {
            double q1 = Clamp01((t - 1.05) / 1.15);
            double pr = t < 2.20 ? q1 : (t < 2.45 ? 0.5 : 0.5 + 0.4 * Clamp01((t - 2.45) / 1.10));
            int pct = (int)Math.Round(pr * 100);
            var pf = Ft($"SCAN  {pct:D2}%", FaceMonoBold, 14, SB(Color.FromArgb(0xD0, 0x9F, 0xE8, 0xFF)));
            dc.PushOpacity(0.85);
            dc.DrawText(pf, new Point(1688 - pf.Width, 806));
            dc.Pop();
        }
    }

    // =====================================================================
    //  工具
    // =====================================================================
    private static T Freeze<T>(T o) where T : Freezable { o.Freeze(); return o; }
    private static SolidColorBrush SB(Color c) => Freeze(new SolidColorBrush(c));
    private static Pen Pen(Color c, double w) => Freeze(new Pen(SB(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
    private static Pen Pen(Brush b, double w) => Freeze(new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });

    private static Brush Halo(Color center, Color mid, Color edge)
    {
        var b = new RadialGradientBrush { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5), RadiusX = 0.5, RadiusY = 0.5 };
        b.GradientStops.Add(new GradientStop(center, 0));
        b.GradientStops.Add(new GradientStop(mid, 0.45));
        b.GradientStops.Add(new GradientStop(edge, 1));
        return Freeze(b);
    }

    private static Brush MakeHaloAbs(Point center, double rx, double ry, Color c0, Color c1, Color c2)
    {
        var b = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = center, GradientOrigin = center, RadiusX = rx, RadiusY = ry };
        b.GradientStops.Add(new GradientStop(c0, 0));
        b.GradientStops.Add(new GradientStop(c1, 0.55));
        b.GradientStops.Add(new GradientStop(c2, 1));
        return Freeze(b);
    }

    private static FormattedText Ft(string text, Typeface face, double size, Brush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush, 1.0);

    private static Geometry BuildTitleGeo(string text, Typeface face, double size, double top)
    {
        var ft = Ft(text, face, size, Brushes.White);
        var g = ft.BuildGeometry(new Point(Cx - ft.Width / 2, top));
        g.Freeze();
        return g;
    }

    private static Geometry ArcGeo(double cx, double cy, double r, double a0, double sweep)
    {
        var p0 = new Point(cx + Math.Cos(a0) * r, cy + Math.Sin(a0) * r);
        var p1 = new Point(cx + Math.Cos(a0 + sweep) * r, cy + Math.Sin(a0 + sweep) * r);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(p0, false, false);
            c.ArcTo(p1, new Size(r, r), 0, sweep > Math.PI, SweepDirection.Clockwise, true, true);
        }
        g.Freeze();
        return g;
    }

    private static Point[] SampleBezier(Point p0, Point p1, Point p2, Point p3, int n)
    {
        var pts = new Point[n + 1];
        for (int i = 0; i <= n; i++)
        {
            double u = i / (double)n, v = 1 - u;
            pts[i] = new Point(
                v * v * v * p0.X + 3 * v * v * u * p1.X + 3 * v * u * u * p2.X + u * u * u * p3.X,
                v * v * v * p0.Y + 3 * v * v * u * p1.Y + 3 * v * u * u * p2.Y + u * u * u * p3.Y);
        }
        return pts;
    }

    private static double[] Cum(Point[] pts)
    {
        var c = new double[pts.Length];
        double acc = 0;
        for (int i = 1; i < pts.Length; i++) { acc += (pts[i] - pts[i - 1]).Length; c[i] = acc; }
        return c;
    }

    private static Point PointAt(Point[] pts, double[] cum, double dist)
    {
        for (int i = 1; i < pts.Length; i++)
        {
            if (dist <= cum[i] || i == pts.Length - 1)
            {
                double seg = cum[i] - cum[i - 1];
                double r = seg > 0.001 ? Math.Max(0, Math.Min(1, (dist - cum[i - 1]) / seg)) : 0;
                return new Point(pts[i - 1].X + (pts[i].X - pts[i - 1].X) * r, pts[i - 1].Y + (pts[i].Y - pts[i - 1].Y) * r);
            }
        }
        return pts[^1];
    }

    private static Geometry PartialPolyline(Point[] pts, double[] cum, double from, double to)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            bool started = false;
            for (int i = 1; i < pts.Length; i++)
            {
                double seg = cum[i] - cum[i - 1];
                if (seg <= 0.0001) continue;
                double a = Math.Max(0, (from - cum[i - 1]) / seg);
                double b = Math.Min(1, (to - cum[i - 1]) / seg);
                if (b > a)
                {
                    var p1 = new Point(pts[i - 1].X + (pts[i].X - pts[i - 1].X) * a, pts[i - 1].Y + (pts[i].Y - pts[i - 1].Y) * a);
                    var p2 = new Point(pts[i - 1].X + (pts[i].X - pts[i - 1].X) * b, pts[i - 1].Y + (pts[i].Y - pts[i - 1].Y) * b);
                    if (!started) { ctx.BeginFigure(p1, false, false); started = true; }
                    ctx.LineTo(p2, true, true);
                }
                if (cum[i] >= to) break;
            }
        }
        geo.Freeze();
        return geo;
    }

    private static double Pulse(double t, double c, double sigma) { double d = (t - c) / sigma; return Math.Exp(-d * d); }
    private static double Sin01(double x) { if (x <= 0 || x >= 1) return 0; return Math.Sin(Math.PI * x); }
    private static double Clamp01(double v) => v < 0 ? 0 : (v > 1 ? 1 : v);
    private static double EaseOut(double x) { x = Clamp01(x); return 1 - Math.Pow(1 - x, 3); }
    private static double EaseInOut(double x) { x = Clamp01(x); return x * x * (3 - 2 * x); }
    private static double Hash(int a, int b)
    {
        unchecked
        {
            uint h = (uint)(a * 374761393 + b * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFFu) / 16777215.0;
        }
    }

    private static BitmapSource BuildGrain(int w, int h, int seed)
    {
        var rng = new Random(seed);
        int stride = w * 4;
        var buf = new byte[stride * h];
        for (int i = 0; i < w * h; i++)
        {
            byte a = (byte)rng.Next(0, 26);
            bool white = rng.Next(0, 3) != 0;
            byte v = white ? a : (byte)0;
            buf[i * 4] = v; buf[i * 4 + 1] = v; buf[i * 4 + 2] = v; buf[i * 4 + 3] = a;
        }
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, buf, stride);
        bmp.Freeze();
        return bmp;
    }
}
