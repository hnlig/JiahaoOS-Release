using System.IO;
using System.Reflection;

namespace JiaohaoOS.Services;

/// <summary>
/// 原版手机开机页动画成片（assets/boot.mp4 = 1920×1080 30fps 2.467s 无音轨 H.264 Main@4.0，由同一份 BootCanvas 离线逐帧录制）：
/// 与 Logo / 掌纹成片同样流式解压到版本缓存 + MediaElement 流式解码，旧电脑无需实时绘制复杂开机特效；缓存命中直接播放。
/// </summary>
public static class BootVideoService
{
    private const string ResourceSuffix = "boot.mp4";
    private const string CacheFileName = "boot_sky_v1.mp4";
    // 与内嵌 assets/boot.mp4 字节数一致
    private const long EmbeddedLength = 1017987;
    private const int BufferSize = 128 * 1024;

    public const double VideoDurationSeconds = 74.0 / 30.0;

    public static Task<string?> EnsureVideoAsync()
    {
        return Task.Run(() =>
        {
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "JiaohaoOS");
                string path = Path.Combine(dir, CacheFileName);
                if (EmbeddedLength > 0)
                {
                    try
                    {
                        var cached = new FileInfo(path);
                        if (cached.Exists && cached.Length == EmbeddedLength) return path;
                    }
                    catch { /* ignore */ }
                }

                var asm = Assembly.GetExecutingAssembly();
                string? resName = asm.GetManifestResourceNames()
                    .FirstOrDefault(n => n.EndsWith(ResourceSuffix, StringComparison.OrdinalIgnoreCase));
                if (resName is null) return null;
                Directory.CreateDirectory(dir);
                using var src = asm.GetManifestResourceStream(resName);
                if (src is null) return null;

                string part = path + ".part";
                try { if (File.Exists(part)) File.Delete(part); } catch { /* ignore */ }
                using (var dst = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize))
                    src.CopyTo(dst, BufferSize);
                try
                {
                    File.Move(part, path, overwrite: true);
                }
                catch
                {
                    try
                    {
                        using var dst2 = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, BufferSize);
                        using var fs2 = File.OpenRead(part);
                        fs2.CopyTo(dst2, BufferSize);
                        File.Delete(part);
                    }
                    catch { return null; }
                }
                return File.Exists(path) ? path : null;
            }
            catch { return null; }
        });
    }

    public static void Cleanup()
    {
        try
        {
            string part = Path.Combine(Path.GetTempPath(), "JiaohaoOS", CacheFileName + ".part");
            if (File.Exists(part)) File.Delete(part);
        }
        catch { /* ignore */ }
    }
}
