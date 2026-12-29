using System.Windows;
using System.Windows.Media;

namespace JiaohaoOS.Controls;

/// <summary>轻量速率面积折线图，使用 StreamGeometry 一次性绘制。</summary>
public sealed class RateChart : FrameworkElement
{
    public static readonly DependencyProperty SamplesProperty = DependencyProperty.Register(
        nameof(Samples), typeof(IReadOnlyList<double>), typeof(RateChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Color), typeof(RateChart),
        new FrameworkPropertyMetadata(Color.FromArgb(0xFF, 0x22, 0xD3, 0xEE), FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double>? Samples
    {
        get => (IReadOnlyList<double>?)GetValue(SamplesProperty);
        set => SetValue(SamplesProperty, value);
    }

    public Color Accent
    {
        get => (Color)GetValue(AccentProperty);
        set => SetValue(AccentProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth, h = ActualHeight;
        if (w < 10 || h < 10) return;

        // 网格基线
        var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(0x45, 0x1B, 0x2E, 0x40)), 1);
        for (int i = 1; i <= 3; i++)
        {
            double y = h * i / 4.0;
            dc.DrawLine(gridPen, new Point(0, y), new Point(w, y));
        }

        var data = Samples;
        if (data is null || data.Count < 2) return;
        double max = 0;
        foreach (var v in data) if (v > max) max = v;
        if (max <= 0) return;

        double stepX = w / (data.Count - 1);
        var pts = new Point[data.Count];
        for (int i = 0; i < data.Count; i++)
            pts[i] = new Point(i * stepX, h - 6 - (data[i] / max) * (h - 14));

        var line = new StreamGeometry();
        using (var c = line.Open())
        {
            c.BeginFigure(pts[0], false, false);
            for (int i = 1; i < pts.Length; i++) c.LineTo(pts[i], true, false);
        }
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Accent), 2)
        {
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        }, line);

        var area = new StreamGeometry();
        using (var c = area.Open())
        {
            c.BeginFigure(new Point(pts[0].X, h), true, true);
            c.LineTo(pts[0], true, false);
            for (int i = 1; i < pts.Length; i++) c.LineTo(pts[i], true, false);
            c.LineTo(new Point(pts[^1].X, h), true, false);
        }
        var fill = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0x33, Accent.R, Accent.G, Accent.B), 0),
                new GradientStop(Color.FromArgb(0x00, Accent.R, Accent.G, Accent.B), 1)
            }
        };
        dc.DrawGeometry(fill, null, area);
    }
}
