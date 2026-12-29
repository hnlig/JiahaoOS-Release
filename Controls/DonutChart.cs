using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace JiaohaoOS.Controls;

/// <summary>轻量矢量环图：按类型占比分段绘制，无定时器、无子元素。</summary>
public sealed class DonutChart : FrameworkElement
{
    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(
        nameof(Segments), typeof(IReadOnlyList<double>), typeof(DonutChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double>? Segments
    {
        get => (IReadOnlyList<double>?)GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    private static readonly Color[] Palette =
    {
        Color.FromArgb(0xFF, 0x22, 0xD3, 0xEE),
        Color.FromArgb(0xFF, 0x34, 0xD3, 0x99),
        Color.FromArgb(0xFF, 0xF5, 0x9E, 0x0B),
        Color.FromArgb(0xFF, 0xFB, 0x71, 0x85),
        Color.FromArgb(0xFF, 0x8B, 0x5C, 0xF6),
        Color.FromArgb(0xFF, 0x60, 0xA5, 0xFA),
        Color.FromArgb(0xFF, 0x94, 0xA3, 0xB8)
    };

    public static Color GetSegmentColor(int index) => Palette[index % Palette.Length];

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth, h = ActualHeight;
        if (w < 20 || h < 20) return;

        double cx = w / 2, cy = h / 2;
        double r = Math.Min(w, h) / 2 - 10;
        if (r <= 4) return;
        double thick = Math.Max(8, r * 0.24);

        // 底环
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0xFF, 0x19, 0x2B, 0x3C)), thick),
            new Point(cx, cy), r - thick / 2, r - thick / 2);

        var segs = Segments;
        if (segs is null || segs.Count == 0) return;
        double sum = 0;
        foreach (var v in segs) sum += v;
        if (sum <= 0) return;

        double start = -90.0;
        for (int i = 0; i < segs.Count && i < Palette.Length; i++)
        {
            double sweep = segs[i] / sum * 360.0;
            if (sweep <= 0.3) { start += sweep; continue; }
            double end = start + Math.Min(sweep, 359.5);
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(PointAt(cx, cy, r, start), false, false);
                ctx.ArcTo(PointAt(cx, cy, r, end), new Size(r, r), 0, end - start > 180, SweepDirection.Clockwise, true, true);
            }
            var pen = new Pen(new SolidColorBrush(Palette[i]), thick)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            dc.DrawGeometry(null, pen, geo);
            start = end;
        }
    }

    private static Point PointAt(double cx, double cy, double r, double angleDeg)
    {
        double a = angleDeg * Math.PI / 180.0;
        return new Point(cx + r * Math.Cos(a), cy + r * Math.Sin(a));
    }
}
