using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using JiaohaoOS.Services;

namespace JiaohaoOS.Controls;

/// <summary>
/// 磁盘扫描页右侧固定的「性能实时监控」图表（四行纵向堆叠，随可用高度自适应拉伸）：
/// CPU 使用率 / 内存占用（单曲线，0–100% 固定量程）、磁盘读写（读/写双曲线，自动量程）、网络流量（↓/↑ 双曲线，自动量程）。
/// 1 Hz 低优先级定时器 + 后台线程采样（不阻塞 UI 与扫盘），仅数据到达时重绘；
/// 画笔/画刷/文本/曲线几何预缓存，绘制阶段零新建对象。
/// </summary>
public sealed class PerfMonitorChart : FrameworkElement
{
    private const int MaxSamples = 60;
    private const double HeaderH = 21.0;
    private const double RowGap = 9.0;

    private static readonly Color ColCyan = Color.FromRgb(0x22, 0xD3, 0xEE);
    private static readonly Color ColViolet = Color.FromRgb(0xA7, 0x8B, 0xFA);
    private static readonly Color ColPink = Color.FromRgb(0xFF, 0x6E, 0xC8);
    private static readonly Color ColMint = Color.FromRgb(0x34, 0xD3, 0x99);

    private static readonly Typeface LabelFace = new(new FontFamily("Microsoft YaHei UI, Segoe UI"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface ValueFace = new(new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private PerfMonitorSampler? _sampler; // 首次后台采样时惰性创建，避免占用主界面构建/转场的 UI 时间
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
    private readonly List<double> _cpu = new(MaxSamples);
    private readonly List<double> _mem = new(MaxSamples);
    private readonly List<double> _diskRead = new(MaxSamples);
    private readonly List<double> _diskWrite = new(MaxSamples);
    private readonly List<double> _netDown = new(MaxSamples);
    private readonly List<double> _netUp = new(MaxSamples);

    private bool _sampling, _hasData, _textsReady, _geoDirty = true;
    private double _dpi = 1.0, _geoW, _geoH;
    private PerfMonitorSampler.Snapshot? _snap;

    // 缓存资源
    private readonly Brush[] _lineBrushes = new Brush[4];
    private readonly Pen[] _linePens = new Pen[4];
    private readonly Brush[] _fillBrushes = new Brush[4];
    private readonly Brush[] _dotBrushes = new Brush[4];
    private readonly Brush[] _dotHalos = new Brush[4];
    private Brush _trackBrush = null!, _labelBrush = null!;
    private Pen _trackPen = null!, _gridPen = null!, _dividerPen = null!;
    private readonly Brush[] _valueBrushes = new Brush[4];
    private readonly double[] _valueSize = { 12.5, 11.0, 10.0, 10.0 };

    private readonly FormattedText[] _labels = new FormattedText[4];
    private readonly FormattedText[] _values = new FormattedText[4];

    private const int MaxSeries = 6;
    private readonly Geometry?[] _lineGeos = new Geometry?[MaxSeries];
    private readonly Geometry?[] _fillGeos = new Geometry?[MaxSeries];
    private readonly double[] _lastX = new double[MaxSeries];
    private readonly double[] _lastY = new double[MaxSeries];
    private readonly int[] _seriesColor = new int[MaxSeries];
    private int _seriesCount;

    public PerfMonitorChart()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = true;
        BuildResources();
        _timer.Tick += OnTick;
        Loaded += (_, _) =>
        {
            _timer.Start();
            // 主界面出现后立即采样一次（采样器在窗口构建时已建立基线），避免首秒显示「—」
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => OnTick(null, EventArgs.Empty)));
            InvalidateVisual();
        };
        Unloaded += (_, _) => { _timer.Stop(); };
    }

    private static T Freeze<T>(T obj) where T : Freezable { obj.Freeze(); return obj; }

    private static Brush MakeAreaFill(Color c)
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0x48, c.R, c.G, c.B), 0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, c.R, c.G, c.B), 1));
        return Freeze(b);
    }

    private static Brush MakeDotHalo(Color c)
    {
        var b = new RadialGradientBrush { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5), RadiusX = 0.5, RadiusY = 0.5 };
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0xBB, c.R, c.G, c.B), 0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0x33, c.R, c.G, c.B), 0.5));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, c.R, c.G, c.B), 1));
        return Freeze(b);
    }

    private void BuildResources()
    {
        Color[] cols = { ColCyan, ColViolet, ColPink, ColMint };
        for (int i = 0; i < 4; i++)
        {
            var c = cols[i];
            _lineBrushes[i] = Freeze(new SolidColorBrush(c));
            _linePens[i] = Freeze(new Pen(_lineBrushes[i], 1.55)
            { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            _fillBrushes[i] = MakeAreaFill(c);
            _dotBrushes[i] = Freeze(new SolidColorBrush(c));
            _dotHalos[i] = MakeDotHalo(c);
        }
        _valueBrushes[0] = Freeze(new SolidColorBrush(Color.FromRgb(0x7D, 0xEB, 0xFA)));
        _valueBrushes[1] = Freeze(new SolidColorBrush(Color.FromRgb(0xC9, 0xBC, 0xFF)));
        _valueBrushes[2] = Freeze(new SolidColorBrush(Color.FromRgb(0xE2, 0xF7, 0xFF)));
        _valueBrushes[3] = Freeze(new SolidColorBrush(Color.FromRgb(0x7F, 0xF0, 0xD0)));
        _trackBrush = Freeze(new SolidColorBrush(Color.FromArgb(0xA8, 0x08, 0x18, 0x24)));
        _trackPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x70, 0x1B, 0x30, 0x40)), 1));
        _gridPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x50, 0x2A, 0x44, 0x5A)), 1)
        { DashStyle = new DashStyle(new double[] { 2, 3 }, 0) });
        _dividerPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x55, 0x1E, 0x34, 0x46)), 1));
        _labelBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x8F, 0xA3, 0xB8)));
    }

    private void EnsureTexts()
    {
        if (_textsReady) return;
        _textsReady = true;
        _dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        string[] labels = { "CPU 使用率", "内存占用", "磁盘读写", "网络流量" };
        for (int i = 0; i < 4; i++)
        {
            _labels[i] = new FormattedText(labels[i], CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                LabelFace, 10, _labelBrush, _dpi);
            _values[i] = MakeValue("—", _valueBrushes[i], i);
        }
    }

    private FormattedText MakeValue(string text, Brush brush, int row) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, ValueFace, _valueSize[row], brush, _dpi);

    private void OnTick(object? sender, EventArgs e)
    {
        if (_sampling || !IsVisible) return;
        if (Window.GetWindow(this) is Window win && win.WindowState == WindowState.Minimized) return;
        _sampling = true;
        Task.Run(() =>
        {
            PerfMonitorSampler.Snapshot? snap = null;
            try
            {
                var sampler = _sampler;
                if (sampler is null)
                {
                    // 后台线程首次打开 PDH 查询并等待基线差分（约 0.3 s，不阻塞 UI）
                    sampler = new PerfMonitorSampler();
                    Thread.Sleep(320);
                    _sampler = sampler;
                }
                snap = sampler.Sample();
            }
            catch { /* ignore */ }
            try
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                {
                    _sampling = false;
                    if (snap is not null) Apply(snap);
                }));
            }
            catch { _sampling = false; }
        });
    }

    private void Apply(PerfMonitorSampler.Snapshot s)
    {
        EnsureTexts();
        _snap = s;
        _hasData = true;

        Push(_cpu, s.CpuPercent);
        Push(_mem, s.MemPercent);
        Push(_diskRead, s.DiskAvailable ? s.DiskReadMBps : 0);
        Push(_diskWrite, s.DiskAvailable ? s.DiskWriteMBps : 0);
        Push(_netDown, s.NetAvailable ? s.NetRecvKBps : 0);
        Push(_netUp, s.NetAvailable ? s.NetSentKBps : 0);

        _values[0] = MakeValue($"{s.CpuPercent:F1}%", _valueBrushes[0], 0);
        _values[1] = MakeValue($"{s.MemPercent:F0}% · {s.MemUsedGB:F1}/{s.MemTotalGB:F1} GB", _valueBrushes[1], 1);
        _values[2] = MakeValue(s.DiskAvailable ? $"读 {s.DiskReadMBps:F1} · 写 {s.DiskWriteMBps:F1} MB/s" : "N/A", _valueBrushes[2], 2);
        _values[3] = MakeValue(s.NetAvailable ? $"↓ {s.NetRecvKBps:F1} · ↑ {s.NetSentKBps:F1} KB/s" : "N/A", _valueBrushes[3], 3);

        _geoDirty = true;
        InvalidateVisual();
    }

    private static void Push(List<double> list, double value)
    {
        list.Add(value);
        if (list.Count > MaxSamples) list.RemoveAt(0);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        _geoDirty = true;
        InvalidateVisual();
    }

    private static double NiceCeil(double max, double floor)
    {
        if (max <= floor) return floor;
        double step = Math.Pow(10, Math.Floor(Math.Log10(max)));
        double f = max / step;
        double nf = f <= 1 ? 1 : f <= 2 ? 2 : f <= 5 ? 5 : 10;
        return nf * step;
    }

    private void ChartRect(int row, double W, double H, out double x, out double y, out double w, out double h)
    {
        double rowH = H / 4.0;
        double top = row * rowH;
        x = 2;
        w = Math.Max(10, W - 4);
        y = top + HeaderH;
        h = Math.Max(8, rowH - HeaderH - RowGap);
    }

    private void RebuildGeometries(double W, double H)
    {
        _geoDirty = false;
        _geoW = W; _geoH = H;
        _seriesCount = 0;
        for (int i = 0; i < MaxSeries; i++) { _lineGeos[i] = null; _fillGeos[i] = null; }
        if (!_hasData) return;

        ChartRect(0, W, H, out double x0, out double y0, out double w0, out double h0);
        AddSeries(_cpu, 0, x0, y0, w0, h0, 100);
        ChartRect(1, W, H, out double x1, out double y1, out double w1, out double h1);
        AddSeries(_mem, 1, x1, y1, w1, h1, 100);

        double diskMax = 0;
        foreach (var v in _diskRead) if (v > diskMax) diskMax = v;
        foreach (var v in _diskWrite) if (v > diskMax) diskMax = v;
        double diskScale = NiceCeil(diskMax, 1.0);
        ChartRect(2, W, H, out double x2, out double y2, out double w2, out double h2);
        AddSeries(_diskRead, 0, x2, y2, w2, h2, diskScale);
        AddSeries(_diskWrite, 2, x2, y2, w2, h2, diskScale);

        double netMax = 0;
        foreach (var v in _netDown) if (v > netMax) netMax = v;
        foreach (var v in _netUp) if (v > netMax) netMax = v;
        double netScale = NiceCeil(netMax, 10.0);
        ChartRect(3, W, H, out double x3, out double y3, out double w3, out double h3);
        AddSeries(_netDown, 3, x3, y3, w3, h3, netScale);
        AddSeries(_netUp, 1, x3, y3, w3, h3, netScale);
    }

    private void AddSeries(List<double> data, int colorIdx, double x, double y, double w, double h, double max)
    {
        int n = data.Count;
        if (n == 0 || max <= 0) return;
        int si = _seriesCount++;
        if (si >= MaxSeries) return;

        // 样本不足 60 点时按当前点数铺满图表宽度（随时间推移平滑压缩），避免初期曲线挤在右侧
        double stepX = w / Math.Max(1, n - 1);
        var pts = new Point[n];
        for (int i = 0; i < n; i++)
        {
            double v = Math.Max(0, Math.Min(max, data[i]));
            double px = x + w - (n - 1 - i) * stepX;
            double py = y + h - (v / max) * h;
            pts[i] = new Point(px, py);
        }
        _lastX[si] = pts[n - 1].X;
        _lastY[si] = pts[n - 1].Y;
        _seriesColor[si] = colorIdx;

        if (n < 2) return;

        // 平滑曲线（Catmull-Rom → 三次贝塞尔）
        var line = new StreamGeometry();
        using (var ctx = line.Open())
        {
            ctx.BeginFigure(pts[0], false, false);
            for (int i = 0; i < n - 1; i++)
            {
                var p0 = pts[Math.Max(0, i - 1)];
                var p1 = pts[i];
                var p2 = pts[i + 1];
                var p3 = pts[Math.Min(n - 1, i + 2)];
                var c1 = new Point(p1.X + (p2.X - p0.X) / 6.0, p1.Y + (p2.Y - p0.Y) / 6.0);
                var c2 = new Point(p2.X - (p3.X - p1.X) / 6.0, p2.Y - (p3.Y - p1.Y) / 6.0);
                ctx.BezierTo(c1, c2, p2, true, true);
            }
        }
        line.Freeze();
        _lineGeos[si] = line;

        var fill = new StreamGeometry();
        using (var ctx = fill.Open())
        {
            double baseY = y + h;
            ctx.BeginFigure(new Point(pts[0].X, baseY), true, true);
            ctx.LineTo(pts[0], true, false);
            for (int i = 0; i < n - 1; i++)
            {
                var p0 = pts[Math.Max(0, i - 1)];
                var p1 = pts[i];
                var p2 = pts[i + 1];
                var p3 = pts[Math.Min(n - 1, i + 2)];
                var c1 = new Point(p1.X + (p2.X - p0.X) / 6.0, p1.Y + (p2.Y - p0.Y) / 6.0);
                var c2 = new Point(p2.X - (p3.X - p1.X) / 6.0, p2.Y - (p3.Y - p1.Y) / 6.0);
                ctx.BezierTo(c1, c2, p2, true, true);
            }
            ctx.LineTo(new Point(pts[n - 1].X, baseY), true, false);
        }
        fill.Freeze();
        _fillGeos[si] = fill;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double W = ActualWidth, H = ActualHeight;
        if (W < 80 || H < 80) return;
        EnsureTexts();
        if (_geoDirty || Math.Abs(_geoW - W) > 0.5 || Math.Abs(_geoH - H) > 0.5) RebuildGeometries(W, H);

        double rowH = H / 4.0;
        int[] dotColors = { 0, 1, 0, 3 };
        for (int r = 0; r < 4; r++)
        {
            double top = r * rowH;
            if (r > 0)
                dc.DrawLine(_dividerPen, new Point(2, top - RowGap * 0.5), new Point(W - 2, top - RowGap * 0.5));

            // 指标色点 + 标签
            dc.DrawEllipse(_dotBrushes[dotColors[r]], null, new Point(6, top + 11.5), 2.4, 2.4);
            dc.DrawText(_labels[r], new Point(13, top + 2));
            var val = _values[r];
            double valueY = top + (r < 2 ? 0.8 : 2.2);
            dc.DrawText(val, new Point(W - 2 - val.Width, valueY));

            ChartRect(r, W, H, out double x, out double y, out double w, out double h);
            dc.DrawRoundedRectangle(_trackBrush, _trackPen, new Rect(x, y, w, h), 5, 5);
            if (r < 2)
            {
                double midY = y + h * 0.5;
                dc.DrawLine(_gridPen, new Point(x + 4, midY), new Point(x + w - 4, midY));
            }
        }

        if (!_hasData) return;

        for (int si = 0; si < _seriesCount; si++)
        {
            var fill = _fillGeos[si];
            var line = _lineGeos[si];
            int ci = _seriesColor[si];
            if (fill is not null) dc.DrawGeometry(_fillBrushes[ci], null, fill);
            if (line is not null) dc.DrawGeometry(null, _linePens[ci], line);

            var p = new Point(_lastX[si], _lastY[si]);
            dc.DrawEllipse(_dotHalos[ci], null, p, 5.0, 5.0);
            dc.DrawEllipse(_dotBrushes[ci], null, p, 1.9, 1.9);
        }
    }
}
