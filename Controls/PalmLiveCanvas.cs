using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace JiaohaoOS.Controls;

/// <summary>
/// 代码版掌纹解锁实时动画（纯 WPF OnRender，无视频解码）：待机锁定帧 → 按下开始扫描 → 验证通过。
/// 与视频版（PalmVideoWindow + palm.mp4）视觉语言一致：深蓝冷青底、手形轮廓与掌纹、粒子汇聚、扫描带、
/// 右侧紧凑掌纹验证点、验证闪白与扩散环；Timer 30 FPS，全部画笔/画刷冻结复用。
/// </summary>
public sealed class PalmLiveCanvas : FrameworkElement
{
    public event Action? Verified;

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Random _rng = new(20261228);
    private readonly double[] _px = new double[76], _py = new double[76], _pr = new double[76], _pp = new double[76];
    private readonly Brush _bg, _bloomCyan, _bloomViolet, _bloomMint, _scanBand, _flash;
    private readonly Pen _handPen, _handGlow, _ridgePen, _linePen, _lineDonePen, _scanPen, _scanGlow, _padPen, _linkPen, _ringOuter, _ringInner, _flashRing;
    private readonly Brush[] _dots = new Brush[4];
    private readonly Brush _textBrush, _okBrush, _subBrush, _flashDot;
    private readonly Typeface _zh = new(new FontFamily("Microsoft YaHei UI, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private readonly Typeface _mono = new(new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private int _state; // 0 idle, 1 scanning, 2 verified, 3 done
    private double _scanStart, _verifiedAt, _lastTick;
    private bool _running, _raised;
    private string _status = "等待掌纹验证  ·  AWAITING PALM VERIFY";

    public PalmLiveCanvas()
    {
        ClipToBounds = true;
        _bg = Freeze(new LinearGradientBrush(Color.FromRgb(0x04, 0x0A, 0x16), Color.FromRgb(0x02, 0x05, 0x0B), new Point(0, 0), new Point(0.4, 1)));
        _bloomCyan = Halo(Color.FromArgb(0x3A, 0x22, 0xD3, 0xEE), Color.FromArgb(0x00, 0x22, 0xD3, 0xEE));
        _bloomViolet = Halo(Color.FromArgb(0x30, 0x8B, 0x5C, 0xF6), Color.FromArgb(0x00, 0x8B, 0x5C, 0xF6));
        _bloomMint = Halo(Color.FromArgb(0x2A, 0x34, 0xD3, 0x99), Color.FromArgb(0x00, 0x34, 0xD3, 0x99));
        _handGlow = Pen(Color.FromArgb(0x55, 0x22, 0xD3, 0xEE), 14);
        _handPen = Pen(Color.FromArgb(0xF0, 0xBF, 0xEF, 0xFF), 2.2);
        _ridgePen = Pen(Color.FromArgb(0x66, 0x9F, 0xE8, 0xFF), 1.0);
        _linePen = Pen(Color.FromArgb(0x55, 0x9F, 0xE8, 0xFF), 2.4);
        _lineDonePen = Pen(Color.FromArgb(0xF0, 0x9F, 0xF0, 0xE4), 2.6);
        _scanPen = Pen(Color.FromArgb(0xF0, 0xE6, 0xFB, 0xFF), 2.2);
        _scanGlow = Pen(Color.FromArgb(0x66, 0x22, 0xD3, 0xEE), 12);
        _padPen = Pen(Color.FromArgb(0xCC, 0x22, 0xD3, 0xEE), 2.0);
        var lb = new SolidColorBrush(Color.FromArgb(0x88, 0x9F, 0xE8, 0xFF)); lb.Freeze();
        var lp = new Pen(lb, 1.2) { DashStyle = new DashStyle(new double[] { 4, 5 }, 0), StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; lp.Freeze();
        _linkPen = lp;
        _ringOuter = Pen(Color.FromArgb(0xCC, 0x9F, 0xF0, 0xE4), 2.4);
        _ringInner = Pen(Color.FromArgb(0x99, 0x67, 0xE8, 0xF9), 1.8);
        _flashRing = Pen(Color.FromArgb(0x88, 0x67, 0xE8, 0xF9), 1.2);
        var sg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        sg.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x22, 0xD3, 0xEE), 0));
        sg.GradientStops.Add(new GradientStop(Color.FromArgb(0x66, 0x22, 0xD3, 0xEE), 0.85));
        sg.GradientStops.Add(new GradientStop(Color.FromArgb(0xAA, 0xE6, 0xFB, 0xFF), 1));
        _scanBand = Freeze(sg);
        _flash = Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0x9F, 0xF0, 0xE4)));
        _dots[0] = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0x9F, 0xE8, 0xFF)));
        _dots[1] = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0x9E, 0xDB)));
        _dots[2] = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0x34, 0xD3, 0x99)));
        _dots[3] = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0x9F, 0xF0, 0xE4)));
        _textBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xE8, 0xF4, 0xFF)));
        _okBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x9F, 0xF0, 0xE4)));
        _subBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xCC, 0x9F, 0xE8, 0xFF)));
        _flashDot = Freeze(new SolidColorBrush(Color.FromArgb(0xE6, 0xE6, 0xFB, 0xFF)));
        for (int i = 0; i < _px.Length; i++)
        {
            double ang = _rng.NextDouble() * Math.PI * 2, rad = 0.14 + _rng.NextDouble() * 0.34;
            _px[i] = Math.Cos(ang) * rad; _py[i] = Math.Sin(ang) * rad * 1.15;
            _pr[i] = 1.2 + _rng.NextDouble() * 2.2; _pp[i] = _rng.NextDouble() * 6.28;
        }
        _timer.Tick += OnTick;
    }

    private static T Freeze<T>(T o) where T : Freezable { o.Freeze(); return o; }
    private static Brush Halo(Color c, Color edge)
    {
        var b = new RadialGradientBrush { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5), RadiusX = 0.5, RadiusY = 0.5 };
        b.GradientStops.Add(new GradientStop(c, 0)); b.GradientStops.Add(new GradientStop(edge, 1));
        b.Freeze(); return b;
    }
    private static Pen Pen(Color c, double w)
    {
        var b = new SolidColorBrush(c); b.Freeze();
        var p = new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        p.Freeze(); return p;
    }

    public void Begin()
    {
        if (_running) return;
        _running = true; _state = 0; _raised = false; _status = "等待掌纹验证  ·  AWAITING PALM VERIFY";
        _clock.Restart(); _lastTick = 0;
        _timer.Start();
        InvalidateVisual();
    }

    public void Stop() { _running = false; _timer.Stop(); }

    public void Trigger()
    {
        if (!_running || _state != 0) return;
        _state = 1; _scanStart = _clock.Elapsed.TotalSeconds;
        _status = "SCANNING PALM RIDGE PATTERN ...";
        InvalidateVisual();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (!_running) return;
        double now = _clock.Elapsed.TotalSeconds;
        if (now - _lastTick < 0.030) return;
        _lastTick = now;
        if (_state == 1)
        {
            double st = now - _scanStart;
            if (st > 2.6)
            {
                _state = 2; _verifiedAt = now;
                _status = "IDENTITY VERIFIED  ·  MATCH 99.97%  ·  ACCESS GRANTED";
            }
            else if (st > 2.0) _status = "VERIFYING IDENTITY ...";
            else if (st > 1.1) _status = "CROSS-CHECKING ENCRYPTED RIDGE MAP ...";
        }
        else if (_state == 2 && !_raised && now - _verifiedAt > 0.55)
        {
            _raised = true; _state = 3;
            try { Verified?.Invoke(); } catch { /* ignore */ }
            return;
        }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth, h = ActualHeight;
        if (w < 40 || h < 40) return;
        dc.DrawRectangle(_bg, null, new Rect(0, 0, w, h));
        double t = _running ? _clock.Elapsed.TotalSeconds : 0;
        bool ls = w > h * 1.15;
        double cx = w * (ls ? 0.46 : 0.5), cy = h * (ls ? 0.54 : 0.43);
        double scale = ls ? Math.Min(w / 900, h / 505) : Math.Min(w / 390, h / 760);
        double scanP = 0, scanY = double.NaN, flash = 0;
        if (_state == 1)
        {
            double stq = t - _scanStart;
            if (stq < 1.25) { scanP = stq / 1.25; scanY = cy + 112 * scale * (scanP * 2 - 1); }
            else if (stq < 2.0) scanP = 1;
            else if (stq < 2.6) { scanP = 1; scanY = cy + 112 * scale * (1 - (stq - 2.0) / 0.6 * 2); }
        }
        else if (_state >= 2) { scanP = 1; flash = _state == 2 ? Math.Max(0, 1 - (t - _verifiedAt) / 0.5) : 0; }
        bool ok = _state >= 2;
        // 光晕
        dc.DrawEllipse(_bloomCyan, null, new Point(w * (0.35 + Math.Sin(t * 0.35) * 0.04), h * 0.32), w * 0.42, w * 0.42);
        dc.DrawEllipse(_bloomViolet, null, new Point(w * (ls ? 0.8 : 0.78), h * 0.55), w * 0.36, w * 0.36);
        dc.DrawEllipse(_bloomMint, null, new Point(cx, cy + h * 0.2), w * 0.34, w * 0.3);
        // 粒子
        double conv = _state == 0 ? 0 : (ok ? 0.9 : scanP);
        for (int i = 0; i < _px.Length; i++)
        {
            double a = t * 0.25 * (i % 2 == 0 ? 1 : -1) + _pp[i];
            double rr = (0.14 + (_pr[i] - 1.2) * 0.09) * (1 - conv * 0.58);
            double x = cx + Math.Cos(a) * rr * w * 1.3 + Math.Sin(t * 0.8 + i) * 6;
            double y = cy + Math.Sin(a) * rr * h * 0.9 + Math.Cos(t * 0.7 + i * 1.7) * 6;
            double tw = 0.3 + 0.7 * (0.5 + 0.5 * Math.Sin(t * 1.6 + _pp[i]));
            dc.PushOpacity((_state == 0 ? 0.5 : 0.75) * tw);
            dc.DrawEllipse(_dots[(i + (ok ? 3 : 0)) % 4], null, new Point(x, y), _pr[i] * (1 - conv * 0.35), _pr[i] * (1 - conv * 0.35));
            dc.Pop();
        }
        // 手掌坐标
        dc.PushTransform(new TranslateTransform(cx, cy));
        dc.PushTransform(new ScaleTransform(scale, scale));
        // 掌心 + 手指（胶囊形圆角）
        var body = new RectangleGeometry(new Rect(-60, -22, 120, 134), 34, 34);
        dc.DrawGeometry(null, _handGlow, body);
        dc.DrawGeometry(null, _handPen, body);
        (double x1, double y1, double x2, double y2, double lw)[] fingers =
        {
            (-42, -26, -58, -86, 26), (-13, -40, -17, -106, 27), (18, -38, 27, -100, 26), (47, -22, 65, -76, 23), (-52, 34, -98, 6, 29)
        };
        foreach (var f in fingers)
        {
            dc.DrawLine(new Pen(_handGlow.Brush, f.lw + 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(f.x1, f.y1), new Point(f.x2, f.y2));
            dc.DrawLine(new Pen(_handPen.Brush, f.lw) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(f.x1, f.y1), new Point(f.x2, f.y2));
        }
        // 脊线（掌心同心弧，裁剪到掌心范围）
        dc.PushClip(new RectangleGeometry(new Rect(-58, -20, 116, 130), 32, 32));
        for (double r = 26; r <= 112; r += 14)
            dc.DrawEllipse(null, _ridgePen, new Point(0, 40), r * 0.82, r);
        if (!double.IsNaN(scanY))
        {
            double gy = (scanY - cy) / scale;
            dc.DrawRectangle(_scanBand, null, new Rect(-110, gy - 48, 220, 58));
            dc.DrawLine(_scanGlow, new Point(-92, gy), new Point(96, gy));
            dc.DrawLine(_scanPen, new Point(-92, gy), new Point(96, gy));
        }
        // 4 条掌纹
        var lines = new (double[] pts, double at)[]
        {
            (new double[]{ -50, 6, -14, -8, 22, 8, 54, 4 }, 0.12),
            (new double[]{ -46, 38, -8, 26, 20, 40, 50, 34 }, 0.34),
            (new double[]{ -48, 68, -24, 44, 2, 70, 34, 98 }, 0.56),
            (new double[]{ 6, 96, 10, 58, 16, 26, 22, 2 }, 0.78)
        };
        double prog = ok ? 1 : scanP;
        for (int i = 0; i < lines.Length; i++)
        {
            double lp = Math.Max(0, Math.Min(1, (prog - lines[i].at) / 0.22));
            if (lp <= 0) continue;
            var p = lines[i].pts;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(p[0], p[1]), false, false);
                c.BezierTo(new Point(p[2], p[3]), new Point(p[4], p[5]), new Point(p[6], p[7]), true, true);
            }
            g.Freeze();
            dc.PushOpacity(lp);
            dc.DrawGeometry(null, ok ? _lineDonePen : _linePen, g);
            dc.Pop();
        }
        dc.Pop(); // clip
        // 验证扩散环
        if (_state >= 2)
        {
            double vt = t - _verifiedAt;
            for (int i = 0; i < 2; i++)
            {
                double q = (vt - i * 0.16) / 0.7;
                if (q <= 0 || q >= 1) continue;
                dc.PushOpacity((1 - q) * 0.85);
                double rr = 80 + 190 * (1 - Math.Pow(1 - q, 2));
                dc.DrawEllipse(null, i == 0 ? _ringOuter : _ringInner, new Point(0, 26), rr, rr);
                dc.Pop();
            }
        }
        dc.Pop(); // scale
        dc.Pop(); // translate
        // 右侧紧凑掌纹验证点 + 连线
        double padX = ls ? w - 86 : w - 56, padY = ls ? cy + 10 : cy + 96 * scale + 20;
        double pulse = 0.5 + 0.5 * Math.Sin(t * 2.4);
        dc.PushOpacity(0.85);
        dc.DrawEllipse(null, ok ? _ringOuter : _padPen, new Point(padX, padY), 24 + pulse * 3, 24 + pulse * 3);
        dc.DrawEllipse(null, _flashRing, new Point(padX, padY), 31 + pulse * 4, 31 + pulse * 4);
        dc.Pop();
        dc.DrawEllipse(_dots[ok ? 3 : 0], null, new Point(padX, padY), 4.5, 4.5);
        dc.DrawLine(_linkPen, new Point(cx + 72 * scale, cy + 14 * scale), new Point(padX - 38, padY));
        // 标题
        DrawText(dc, "掌纹认证", 28, _textBrush, ls ? new Point(24, 32) : new Point((w - Measure("掌纹认证", 28, _zh).Width) / 2, 50), _zh);
        DrawText(dc, "PALM BIOMETRIC AUTHENTICATION", 10, _subBrush, ls ? new Point(26, 74) : new Point((w - Measure("PALM BIOMETRIC AUTHENTICATION", 10, _mono).Width) / 2, 96), _mono);
        // 状态文字
        var st = Measure(_status, 12.5, _mono);
        double stX = (w - st.Width) / 2, stY = ls ? h - 54 : h - 138;
        dc.PushOpacity(0.92);
        dc.DrawRoundedRectangle(Freeze(new SolidColorBrush(ok ? Color.FromArgb(0xCC, 0x08, 0x24, 0x20) : Color.FromArgb(0xAA, 0x05, 0x0E, 0x1A))), ok ? Pen(Color.FromArgb(0x88, 0x34, 0xD3, 0x99), 1) : null, new Rect(stX - 14, stY - 8, st.Width + 28, st.Height + 16), 10, 10);
        dc.Pop();
        DrawText(dc, _status, 12.5, ok ? _okBrush : _textBrush, new Point(stX, stY), _mono);
        if (flash > 0.01) { dc.PushOpacity(flash * flash * 0.42); dc.DrawRectangle(_flash, null, new Rect(0, 0, w, h)); dc.Pop(); }
    }

    private FormattedText Measure(string text, double size, Typeface face)
        => new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, _textBrush, 1.0);
    private void DrawText(DrawingContext dc, string text, double size, Brush brush, Point origin, Typeface face)
        => dc.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush, 1.0), origin);
}
