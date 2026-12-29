using System.IO;
using System.Reflection;

namespace JiaohaoOS.Services;

/// <summary>
/// Logo 开场视频资源管理（赛博故障风暴 5.10s · 1920×1080 30fps · H.264 Main@4.0，无音轨）：
/// 以流式方式把内嵌 MP4 解压/复制到 %TEMP%\JiaohaoOS 缓存文件（128KB 缓冲，不整段读入内存），
/// 首次启动写入、后续启动命中同长度缓存即秒开；运行期由 MediaElement/Media Foundation 直接从文件流式播放；
/// 背景音乐由 MusicService 从启动起连续播放默认曲目《嘉豪の小曲完整版》，不切歌、不定位高潮、不依赖视频音轨。
/// 版本名固定，升级视频时旧文件自动被新内容覆盖。
/// </summary>
public static class IntroVideoService
{
    public const double VideoDurationSeconds = 5.10;
    private const string ResourceSuffix = "intro.mp4";
    private const string CacheFileName = "intro_cyberstorm_logo_v3.mp4";
    private const long EmbeddedVideoLength = 11106537; // 与内嵌 assets/intro.mp4（无音轨 H.264 Main@4.0）字节数一致：命中缓存时无需再碰程序集资源
    private const int BufferSize = 128 * 1024;

    /// <summary>后台准备视频文件（解压或命中缓存），返回可供 MediaElement 播放的绝对路径；失败返回 null。</summary>
    public static Task<string?> EnsureVideoAsync()
    {
        return Task.Run(() =>
        {
            try
            {
                string dir0 = Path.Combine(Path.GetTempPath(), "JiaohaoOS");
                string path0 = Path.Combine(dir0, CacheFileName);
                var cached = new FileInfo(path0);
                // 优先命中版本缓存：不打开内嵌资源流，避免单文件自解压包额外解压/映射与内存占用
                if (cached.Exists && cached.Length == EmbeddedVideoLength) return path0;
            }
            catch { /* ignore */ }

            try
            {
                var asm = Assembly.GetExecutingAssembly();
                string? resName = asm.GetManifestResourceNames()
                    .FirstOrDefault(n => n.EndsWith(ResourceSuffix, StringComparison.OrdinalIgnoreCase));
                if (resName is null) return null;

                string dir = Path.Combine(Path.GetTempPath(), "JiaohaoOS");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, CacheFileName);

                using var src = asm.GetManifestResourceStream(resName);
                if (src is null) return null;
                long expected = src.CanSeek ? src.Length : -1;

                // 命中缓存：长度一致直接播放（后续开机零解压、零额外内存）
                try
                {
                    var fi = new FileInfo(path);
                    if (fi.Exists && (expected <= 0 || fi.Length == expected)) return path;
                }
                catch { /* ignore */ }

                // 流式复制到临时 .part 再原子替换，避免半截文件；仅使用 128KB 缓冲
                string part = path + ".part";
                try
                {
                    if (File.Exists(part)) File.Delete(part);
                }
                catch { /* ignore */ }
                using (var dst = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize))
                {
                    src.CopyTo(dst, BufferSize);
                }
                try
                {
                    File.Move(part, path, overwrite: true);
                }
                catch
                {
                    // 目标被占用等情况：尝试直接覆盖写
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

    /// <summary>退出时清理临时音频/视频缓存（视频缓存可选保留以加速下次启动，这里保留供下次直接播放，不占常驻内存）。</summary>
    public static void Cleanup()
    {
        try
        {
            string dir = Path.Combine(Path.GetTempPath(), "JiahaoOS");
            string part = Path.Combine(dir, CacheFileName + ".part");
            if (File.Exists(part)) File.Delete(part);
            // 清理旧版本缓存，避免占用磁盘（当前版本缓存保留，下次开机直接命中）
            foreach (var old in new[] { "intro_cyberstorm_v1.mp4", "intro_cyberstorm_v1.mp4.part", "intro_cyberstorm_logo_v2.mp4", "intro_cyberstorm_logo_v2.mp4.part", "intro_cyberstorm_logo_v3.mp4", "intro_cyberstorm_logo_v3.mp4.part", "intro_cyberstorm_logo_v4.mp4", "intro_cyberstorm_logo_v4.mp4.part" })
            {
                string f = Path.Combine(dir, old);
                if (File.Exists(f)) { try { File.Delete(f); } catch { /* ignore */ } }
            }
        }
        catch { /* ignore */ }
    }
}
