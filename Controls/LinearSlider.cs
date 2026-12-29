using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace JiaohaoOS.Controls;

/// <summary>
/// 水平线性进度条/滑条（音频控件统一使用）：发光渐变填充、金属圆点、支持拖动与滚轮。
/// 纯矢量自绘，画笔缓存，无子元素、无定时器。
/// </summary>
public sealed class LinearSlider : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(LinearSlider),
        new FrameworkPropertyMetadata(0.5, FrameworkPropertyMetadataOptions.AffectsRender, OnValueChanged, CoerceValue));

    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Color), typeof(LinearSlider),
        new FrameworkPropertyMetadata(Color.FromArgb(0xFF, 0x22, 0xD3, 0xEE),
            FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentEndProperty = DependencyProperty.Register(
        nameof(AccentEnd), typeof(Color), typeof(LinearSlider),
        new FrameworkPropertyMetadata(Color.FromArgb(0xFF, 0xFB, 0x71, 0x85),
            FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowTicksProperty = DependencyProperty.Register(
        nameof(ShowTicks), typeof(bool), typeof(LinearSlider),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>数值任意变化（含程序赋值）。</summary>
    public event EventHandler? ValueChanged;

    /// <summary>仅用户拖动/点击/滚轮触发的变化（用于音频 seek 等）。</summary>
    public event EventHandler? UserChanged;

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public Color Accent
    {
        get => (Color)GetValue(AccentProperty);
        set => SetValue(AccentProperty, value);
    }

    public Color AccentEnd
    {
        get => (Color)GetValue(AccentEndProperty);
        set => SetValue(AccentEndProperty, value);
    }

    public bool ShowTicks
    {
        get => (bool)GetValue(ShowTicksProperty);
        set => SetValue(ShowTicksProperty, value);
    }

    public bool IsDragging { get; private set; }

    private const double ThumbRadius = 6.2;
    private const double GlowRadius = 10.0;
    private const double Pad = 10;

    private static object CoerceValue(DependencyObject d, object baseValue)
    {
        double v = (double)baseValue;
        if (double.IsNaN(v) || double.IsInfinity(v)) v = 0;
        return Math.Max(0, Math.Min(1, v));
    }

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((LinearSlider)d).ValueChanged?.Invoke(d, EventArgs.Empty);

    public LinearSlider()
    {
        Focusable = false;
        Cursor = Cursors.Hand;
        MouseLeftButtonDown += (_, e) =>
        {
            IsDragging = true;
            CaptureMouse();
            SetFromX(e.GetPosition(this).X);
            e.Handled = true;
        };
        MouseMove += (_, e) =>
        {
            if (IsDragging) SetFromX(e.GetPosition(this).X);
        };
        MouseLeftButtonUp += (_, _) =>
        {
            if (!IsDragging) return;
            IsDragging = false;
            ReleaseMouseCapture();
        };
        MouseWheel += (_, e) =>
        {
            Value += e.Delta > 0 ? 0.05 : -0.05;
            UserChanged?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        };
    }

    private void SetFromX(double x)
    {
        double w = ActualWidth;
        if (w <= Pad * 2) return;
        double t = (x - Pad) / (w - Pad * 2);
        Value = t;
        UserChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double w = double.IsInfinity(availableSize.Width) ? 180 : availableSize.Width;
        double h = double.IsInfinity(availableSize.Height) ? 22 : availableSize.Height;
        return new Size(w, Math.Max(18, h));
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth, h = ActualHeight;
        if (w < 24 || h < 12) return;

        double left = Pad, right = w - Pad;
        double trackH = 6.0;
        double cy = h / 2;
        double trackW = Math.Max(4, right - left);
        var trackRect = new Rect(left, cy - trackH / 2, trackW, trackH);

        // 轨道底
        var trackBrush = new LinearGradientBrush(
            Color.FromArgb(0xFF, 0x0E, 0x1B, 0x29),
            Color.FromArgb(0xFF, 0x22, 0x3A, 0x50),
            new Point(0, 0), new Point(0, 1));
        var trackPen = new Pen(new SolidColorBrush(Color.FromArgb(0xFF, 0x2B, 0x45, 0x5C)), 1);
        dc.DrawRoundedRectangle(trackBrush, trackPen, trackRect, 3.2, 3.2);

        // 刻度
        if (ShowTicks)
        {
            var tickPen = new Pen(new SolidColorBrush(Color.FromArgb(0x66, 0x8A, 0xA3, 0xB8)), 1);
            for (int i = 0; i <= 10; i++)
            {
                double x = left + trackW * i / 10.0;
                double th = i % 5 == 0 ? 4.5 : 3;
                dc.DrawLine(tickPen, new Point(x, cy + trackH / 2 + 2), new Point(x, cy + trackH / 2 + 2 + th));
            }
        }

        var accent = Accent;
        var accentEnd = AccentEnd;
        double fillW = trackW * Value;

        // 发光底
        if (fillW > 1.5)
        {
            var glowBrush = new LinearGradientBrush(
                Color.FromArgb(0x55, accent.R, accent.G, accent.B),
                Color.FromArgb(0x55, accentEnd.R, accentEnd.G, accentEnd.B),
                new Point(0, 0), new Point(1, 0));
            dc.DrawRoundedRectangle(glowBrush, null, new Rect(left - 1, cy - trackH / 2 - 2.5, fillW + 2, trackH + 5), 5, 5);
        }

        // 渐变填充
        if (fillW > 0.5)
        {
            var fillBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 0),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0xFF, accent.R, accent.G, accent.B), 0),
                    new GradientStop(Color.FromArgb(0xFF, accentEnd.R, accentEnd.G, accentEnd.B), 1)
                }
            };
            dc.DrawRoundedRectangle(fillBrush, null, new Rect(left, cy - trackH / 2, fillW, trackH), 3.2, 3.2);
            // 顶部高光
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), null,
                new Rect(left + 1.5, cy - trackH / 2 + 1, Math.Max(0, fillW - 3), 1.6), 1, 1);
        }

        // 金属圆点（带光晕）
        double tx = left + fillW;
        tx = Math.Max(left, Math.Min(right, tx));
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x55, accent.R, accent.G, accent.B)), null,
            new Point(tx, cy), GlowRadius, GlowRadius);
        var thumbBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0xFF, 0xF8, 0xFC, 0xFF), 0),
                new GradientStop(Color.FromArgb(0xFF, 0xA9, 0xBF, 0xD1), 0.55),
                new GradientStop(Color.FromArgb(0xFF, 0x46, 0x5E, 0x74), 1)
            }
        };
        var thumbPen = new Pen(new SolidColorBrush(Color.FromArgb(0xEE, accent.R, accent.G, accent.B)), 1.6);
        dc.DrawEllipse(thumbBrush, thumbPen, new Point(tx, cy), ThumbRadius, ThumbRadius);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)), null,
            new Point(tx - 1.6, cy - 1.8), 1.5, 1.5);
    }
}
