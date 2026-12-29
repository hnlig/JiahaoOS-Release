using System.IO;
using System.Reflection;

namespace JiaohaoOS.Services;

/// <summary>
/// MVP 结算视频（assets/mvp.mp4 = 用户最新提供的《梦的翅膀》1280×720 横屏 H.264 Constrained Baseline + AAC-LC，22.85s，约 8.39 MB）：
/// 以流式复制（64KB 缓冲）解压到 %TEMP%\JiaohaoOS 版本缓存，不整段读入托管内存；缓存命中直接播放。
/// </summary>
public static class MvpVideoService
{
    private const string ResourceSuffix = "mvp.mp4";
    private const string CacheFileName = "mvp_dream_wings_v2.mp4";
    private const long EmbeddedLength = 8392724; // 与内嵌 assets/mvp.mp4（最新《梦的翅膀》原文件）字节数一致
    private const int BufferSize = 64 * 1024;

    public static Task<string?> EnsureVideoAsync()
    {
        return Task.Run(() =>
        {
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "JiaohaoOS");
                string path = Path.Combine(dir, CacheFileName);
                try
                {
                    var cached = new FileInfo(path);
                    if (cached.Exists && cached.Length == EmbeddedLength) return path;
                }
                catch { /* ignore */ }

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
            try
            {
                string old = Path.Combine(dir, "mvp_dream_wings_v1.mp4");
                if (File.Exists(old)) File.Delete(old);
            }
            catch { /* ignore */ }
        }
        catch { /* ignore */ }
    }
}
