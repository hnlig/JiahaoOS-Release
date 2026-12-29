using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using JiaohaoOS.Services;

namespace JiaohaoOS.Controls;

/// <summary>
/// 轻量 K 线图：红涨绿跌蜡烛、MA5/MA10 均线、成交量柱、价格刻度与鼠标悬停十字线。
/// 纯矢量按需重绘（仅数据更新或鼠标移动时），无定时器、无子元素。
/// </summary>
public sealed class CandleChart : FrameworkElement
{
    public static readonly DependencyProperty CandlesProperty = DependencyProperty.Register(
        nameof(Candles), typeof(IReadOnlyList<StockSimulator.Candle>), typeof(CandleChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<StockSimulator.Candle>? Candles
    {
        get => (IReadOnlyList<StockSimulator.Candle>?)GetValue(CandlesProperty);
        set => SetValue(CandlesProperty, value);
    }

    private static readonly Color UpColor = Color.FromArgb(0xFF, 0xFB, 0x71, 0x85);
    private static readonly Color DownColor = Color.FromArgb(0xFF, 0x34, 0xD3, 0x99);
    private static readonly Color Ma5Color = Color.FromArgb(0xFF, 0xF5, 0x9E, 0x0B);
    private static readonly Color Ma10Color = Color.FromArgb(0xFF, 0x22, 0xD3, 0xEE);
    private static readonly Color GridColor = Color.FromArgb(0x40, 0x1B, 0x2E, 0x40);
    private static readonly Color TextColor = Color.FromArgb(0xFF, 0x8A, 0xA3, 0xB8);
    private static readonly Color TipBg = Color.FromArgb(0xF2, 0x0B, 0x16, 0x24);
    private static readonly Color TipBorder = Color.FromArgb(0xFF, 0x22, 0xD3, 0xEE);

    private static readonly Brush UpBrush = Frozen(new SolidColorBrush(UpColor));
    private static readonly Brush DownBrush = Frozen(new SolidColorBrush(DownColor));
    private static readonly Brush Ma5Brush = Frozen(new SolidColorBrush(Ma5Color));
    private static readonly Brush Ma10Brush = Frozen(new SolidColorBrush(Ma10Color));
    private static readonly Brush TextBrush = Frozen(new SolidColorBrush(TextColor));
    private static readonly Brush TipBgBrush = Frozen(new SolidColorBrush(TipBg));
    private static readonly Pen GridPen = Frozen(new Pen(Frozen(new SolidColorBrush(GridColor)), 1));
    private static readonly Pen Ma5Pen = Frozen(new Pen(Ma5Brush, 1.4));
    private static readonly Pen Ma10Pen = Frozen(new Pen(Ma10Brush, 1.4));
    private static readonly Pen CrossPen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromArgb(0x80, 0x8A, 0xA3, 0xB8))), 1)
    { DashStyle = new DashStyle(new double[] { 4, 4 }, 0) });
    private static readonly Pen TipBorderPen = Frozen(new Pen(Frozen(new SolidColorBrush(TipBorder)), 1));
    private static readonly Typeface Face = new(new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private int _hoverIndex = -1;
    private Point _mousePos;
    private double _dpi = 1.0;

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }

    public CandleChart()
    {
        IsHitTestVisible = true;
        ClipToBounds = true;
        MouseMove += (_, e) => { _mousePos = e.GetPosition(this); UpdateHover(); };
        MouseLeave += (_, _) => { if (_hoverIndex != -1) { _hoverIndex = -1; InvalidateVisual(); } };
    }

    private void UpdateHover()
    {
        var data = Candles;
        if (data is null || data.Count == 0 || ActualWidth < 10) return;
        const double left = 8, right = 62, top = 10, bottom = 8, volRatio = 0.2;
        double plotW = ActualWidth - left - right;
        double plotH = ActualHeight - top - bottom;
        double priceH = plotH * (1 - volRatio) - 6;
        double slot = plotW / data.Count;
        int idx = (int)((_mousePos.X - left) / slot);
        idx = Math.Max(0, Math.Min(data.Count - 1, idx));
        if (_mousePos.X < left || _mousePos.X > left + plotW || _mousePos.Y < top || _mousePos.Y > top + priceH + plotH * volRatio + 6)
            idx = -1;
        if (idx != _hoverIndex)
        {
            _hoverIndex = idx;
            InvalidateVisual();
        }
        else if (idx >= 0)
        {
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth, h = ActualHeight;
        if (w < 60 || h < 60) return;
        _dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        var data = Candles;
        if (data is null || data.Count == 0)
        {
            DrawText(dc, "暂无 K 线数据", 12, w / 2 - 42, h / 2 - 8, TextBrush);
            return;
        }

        const double left = 8, right = 62, top = 10, bottom = 8, volRatio = 0.2;
        double plotW = w - left - right;
        double plotH = h - top - bottom;
        double priceH = plotH * (1 - volRatio) - 6;
        double volTop = top + priceH + 6;
        double volH = plotH * volRatio;
        int n = data.Count;
        double slot = plotW / n;
        double bodyW = Math.Max(2.5, slot * 0.62);

        double hi = double.MinValue, lo = double.MaxValue, maxVol = 0;
        foreach (var c in data)
        {
            if (c.High > hi) hi = c.High;
            if (c.Low < lo) lo = c.Low;
            if (c.Volume > maxVol) maxVol = c.Volume;
        }
        double span = Math.Max(0.0001, hi - lo);
        hi += span * 0.04;
        lo -= span * 0.04;
        span = hi - lo;
        double Y(double price) => top + (hi - price) / span * priceH;

        // 网格与价格刻度
        for (int i = 0; i <= 4; i++)
        {
            double y = top + priceH * i / 4.0;
            dc.DrawLine(GridPen, new Point(left, y), new Point(left + plotW, y));
            double price = hi - span * i / 4.0;
            DrawText(dc, price.ToString("F2"), 10.5, left + plotW + 6, y - 7, TextBrush);
        }
        dc.DrawLine(GridPen, new Point(left, volTop), new Point(left + plotW, volTop));

        // 成交量柱
        for (int i = 0; i < n; i++)
        {
            var c = data[i];
            bool up = c.Close >= c.Open;
            double bh = maxVol > 0 ? Math.Max(1, c.Volume / maxVol * volH) : 1;
            double x = left + slot * (i + 0.5);
            var b = up ? UpBrush : DownBrush;
            dc.PushOpacity(0.42);
            dc.DrawRectangle(b, null, new Rect(x - bodyW / 2, volTop + volH - bh, bodyW, bh));
            dc.Pop();
        }

        // K 线蜡烛
        for (int i = 0; i < n; i++)
        {
            var c = data[i];
            bool up = c.Close >= c.Open;
            var brush = up ? UpBrush : DownBrush;
            var pen = new Pen(brush, 1.2);
            pen.Freeze();
            double x = left + slot * (i + 0.5);
            dc.DrawLine(pen, new Point(x, Y(c.High)), new Point(x, Y(c.Low)));
            double yo = Y(c.Open), yc = Y(c.Close);
            double yTop = Math.Min(yo, yc);
            double bh = Math.Max(1.4, Math.Abs(yo - yc));
            dc.DrawRectangle(brush, null, new Rect(x - bodyW / 2, yTop, bodyW, bh));
        }

        // MA5 / MA10
        DrawMa(dc, data, 5, Ma5Pen, left, slot, Y);
        DrawMa(dc, data, 10, Ma10Pen, left, slot, Y);

        // 最高 / 最低标注
        int hiIdx = 0, loIdx = 0;
        for (int i = 1; i < n; i++)
        {
            if (data[i].High > data[hiIdx].High) hiIdx = i;
            if (data[i].Low < data[loIdx].Low) loIdx = i;
        }
        DrawMarker(dc, left + slot * (hiIdx + 0.5), Y(data[hiIdx].High) - 10, data[hiIdx].High, UpBrush);
        DrawMarker(dc, left + slot * (loIdx + 0.5), Y(data[loIdx].Low) + 2, data[loIdx].Low, DownBrush);

        // 悬停十字线与浮窗
        if (_hoverIndex >= 0 && _hoverIndex < n)
        {
            var c = data[_hoverIndex];
            double x = left + slot * (_hoverIndex + 0.5);
            dc.DrawLine(CrossPen, new Point(x, top), new Point(x, volTop + volH));
            double my = Math.Max(top, Math.Min(top + priceH, _mousePos.Y));
            dc.DrawLine(CrossPen, new Point(left, my), new Point(left + plotW, my));

            double prevClose = _hoverIndex > 0 ? data[_hoverIndex - 1].Close : c.Open;
            double chg = prevClose > 0 ? (c.Close - prevClose) / prevClose * 100 : 0;
            bool up = c.Close >= c.Open;
            string[] lines =
            {
                $"{c.Time:yyyy-MM-dd}",
                $"开 {c.Open:F2}  高 {c.High:F2}",
                $"低 {c.Low:F2}  收 {c.Close:F2}",
                $"涨跌 {(chg >= 0 ? "+" : "")}{chg:F2}%",
                $"量 {c.Volume:F2}"
            };
            double boxW = 150, boxH = lines.Length * 16 + 12;
            double bx = x + 14;
            if (bx + boxW > w - 4) bx = x - boxW - 14;
            double by = Math.Max(4, Math.Min(top, _mousePos.Y - boxH / 2));
            if (_mousePos.Y < top + priceH * 0.5) by = Math.Min(by, top);
            dc.DrawRoundedRectangle(TipBgBrush, TipBorderPen, new Rect(bx, by, boxW, boxH), 6, 6);
            for (int i = 0; i < lines.Length; i++)
            {
                var brush = i == 3 ? (up ? UpBrush : DownBrush) : TextBrush;
                DrawText(dc, lines[i], 11, bx + 10, by + 6 + i * 16, brush);
            }
        }
    }

    private static void DrawMa(DrawingContext dc, IReadOnlyList<StockSimulator.Candle> data, int period,
        Pen pen, double left, double slot, Func<double, double> y)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            bool started = false;
            double sum = 0;
            for (int i = 0; i < data.Count; i++)
            {
                sum += data[i].Close;
                if (i >= period) sum -= data[i - period].Close;
                if (i >= period - 1)
                {
                    double ma = sum / period;
                    double px = left + slot * (i + 0.5);
                    if (!started) { ctx.BeginFigure(new Point(px, y(ma)), false, false); started = true; }
                    else ctx.LineTo(new Point(px, y(ma)), true, false);
                }
            }
        }
        geo.Freeze();
        dc.DrawGeometry(null, pen, geo);
    }

    private void DrawMarker(DrawingContext dc, double x, double y, double price, Brush brush)
    {
        DrawText(dc, price.ToString("F2"), 10, x - 20, y, brush);
    }

    private void DrawText(DrawingContext dc, string text, double size, double x, double y, Brush brush)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            Face, size, brush, _dpi);
        dc.DrawText(ft, new Point(x, y));
    }
}
