using System.IO;
using System.Reflection;

namespace JiaohaoOS.Services;

/// <summary>
/// 掌纹登录界面视频（assets/palm.mp4 = 1920×1080 30fps 5.00s 无音轨 H.264 Main@4.0，离线渲染）：
/// 与 Logo 成片同样采用流式解压到版本缓存 + MediaElement 流式解码，不整段读入托管内存；缓存命中直接播放。
/// </summary>
public static class PalmVideoService
{
    private const string ResourceSuffix = "palm.mp4";
    private const string CacheFileName = "palm_login_v2.mp4";
    // 与内嵌 assets/palm.mp4 字节数一致（低码率 + 每 0.5s 关键帧优化版，约 9.6 Mbps，降低旧机解码负担并支持快速精准定位）
    private const long EmbeddedLength = 6020299;
    /// <summary>触摸确认后成片起播时间（与待机帧 assets/palm_idle.png 同一时刻：手掌已显现、扫描尚未开始）。</summary>
    public const double PlaybackStartSeconds = 0.95;
    private const int BufferSize = 128 * 1024;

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
            string dir = Path.Combine(Path.GetTempPath(), "JiaohaoOS");
            string part = Path.Combine(dir, CacheFileName + ".part");
            if (File.Exists(part)) File.Delete(part);
            string old = Path.Combine(dir, "palm_login_v1.mp4");
            if (File.Exists(old)) File.Delete(old);
        }
        catch { /* ignore */ }
    }
}
