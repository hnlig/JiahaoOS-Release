using System.Windows;
using System.Windows.Media;

namespace JiaohaoOS.Controls;

/// <summary>
/// Jiaohao OS 双笔 Logo 的精确几何（与参考视频逐帧拟合，轮廓 IoU ≈ 0.92）。
/// 归一化坐标 0..1，宽高比 265 : 255；笔顺：大 W 四段 → 大 Λ 两段。
/// SplashCanvas 与 BootCanvas 共用，保证开机动画与系统启动页图形完全一致。
/// </summary>
internal static class LogoMark
{
    public const double Aspect = 255.0 / 265.0; // 高 / 宽

    public static readonly double[][][] Strokes =
    {
        new[] { new[] { 0.030, 0.047 }, new[] { 0.291, 0.966 } },   // W1 左上 → 左下
        new[] { new[] { 0.291, 0.966 }, new[] { 0.494, 0.541 } },   // W2 左下 → 内峰
        new[] { new[] { 0.494, 0.541 }, new[] { 0.708, 0.960 } },   // W3 内峰 → 右下
        new[] { new[] { 0.708, 0.960 }, new[] { 0.960, 0.036 } },   // W4 右下 → 右上
        new[] { new[] { 0.029, 0.933 }, new[] { 0.505, 0.036 } },   // Λ1 左下 → 中心顶点
        new[] { new[] { 0.505, 0.036 }, new[] { 0.988, 0.950 } }    // Λ2 中心顶点 → 右下
    };

    public static Point[] MapStroke(double[][] stroke, double cx, double cy, double width)
    {
        double boxW = width;
        double boxH = width * Aspect;
        double left = cx - boxW * 0.5;
        double top = cy - boxH * 0.5;
        var pts = new Point[stroke.Length];
        for (int j = 0; j < stroke.Length; j++)
            pts[j] = new Point(left + stroke[j][0] * boxW, top + stroke[j][1] * boxH);
        return pts;
    }

    /// <summary>构建完整 Logo 的几何（每条笔画为独立 figure，圆头线帽/圆角连接由画笔决定）。</summary>
    public static Geometry BuildGeometry(double cx, double cy, double width)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            foreach (var st in Strokes)
            {
                var pts = MapStroke(st, cx, cy, width);
                ctx.BeginFigure(pts[0], false, false);
                for (int j = 1; j < pts.Length; j++)
                    ctx.LineTo(pts[j], true, true);
            }
        }
        geo.Freeze();
        return geo;
    }
}
