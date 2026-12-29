using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IntroVideo;

/// <summary>
/// 离线逐帧渲染器：在本机以 2560×1440（超采样）绘制 8 秒赛博故障风暴风格开场动画的 240 帧（30 FPS），
/// 再由 ffmpeg 叠加音频、裁剪为 1920×1080 30fps H.264/AAC 视频。
/// 运行示例：dotnet run -c Release -- frames 2560 1440
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : "frames";
        int width = args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 2560;
        int height = args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 1440;
        bool idleMode = args.Any(a => a.Equals("--palm-idle", StringComparison.OrdinalIgnoreCase));
        bool palmMode = idleMode || args.Any(a => a.Equals("--palm", StringComparison.OrdinalIgnoreCase));
        var nums = args.Where(a => !a.StartsWith("--")).ToArray();
        if (palmMode)
        {
            outDir = nums.Length > 0 ? nums[0] : "frames_palm";
            width = nums.Length > 1 ? int.Parse(nums[1], CultureInfo.InvariantCulture) : 2560;
            height = nums.Length > 2 ? int.Parse(nums[2], CultureInfo.InvariantCulture) : 1440;
        }
        int from = nums.Length > 3 ? int.Parse(nums[3], CultureInfo.InvariantCulture) : 0;
        int to = nums.Length > 4 ? int.Parse(nums[4], CultureInfo.InvariantCulture) : -1;
        const int Fps = 30;
        double Duration = palmMode ? 5.0 : 8.0;
        int total = (int)Math.Round(Fps * Duration);
        if (to < 0 || to > total) to = total;
        Directory.CreateDirectory(outDir);

        PalmRenderer? palm = palmMode ? new PalmRenderer(width, height, idle: idleMode) : null;
        CyberStormRenderer? renderer = palmMode ? null : new CyberStormRenderer(width, height);
        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = from; i < to; i++)
        {
            double t = i / (double)Fps;
            var dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
                if (palm is not null) palm.DrawFrame(dc, t); else renderer!.DrawFrame(dc, t);
            rtb.Clear();
            rtb.Render(dv);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(rtb));
            string file = Path.Combine(outDir, $"f{i:D4}.png");
            using (var fs = File.Create(file)) encoder.Save(fs);
            if (i % 15 == 0 || i == to - 1)
                Console.WriteLine($"frame {i + 1}/{to}  t={t:F2}s  elapsed={sw.Elapsed.TotalSeconds:F1}s");
        }
        Console.WriteLine($"done {from}..{to - 1} in {sw.Elapsed.TotalSeconds:F1}s -> {Path.GetFullPath(outDir)}");
        return 0;
    }
}
