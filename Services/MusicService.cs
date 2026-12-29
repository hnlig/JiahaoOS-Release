using System.IO;
using System.Windows.Media;
using System.Windows.Threading;

namespace JiaohaoOS.Services;

/// <summary>
/// 应用级背景音乐服务（WPF MediaPlayer，不依赖任何窗口/视觉树）：
/// 应用一启动即可播放，贯穿「手机启动页 → Logo 动画 → 主界面」全程连续；
/// 内嵌两首 MP3：0 = 嘉豪の小曲完整版（默认自动播放），1 = Faded - Alan Walker。
/// 支持切歌（播放中切歌继续播放、暂停中切歌保持暂停）、单曲循环、音量/静音、跳转。
/// 全部方法在 UI 线程调用；资源解压在后台/带锁执行。
/// </summary>
public static class MusicService
{
    public sealed record TrackInfo(string Title, string ResourceSuffix, string TempName);

    public static readonly TrackInfo[] Tracks =
    {
        new("嘉豪の小曲完整版", "bgm.mp3", "jiaohao_os_bgm.mp3"),
        new("Faded - Alan Walker", "faded.mp3", "jiaohao_os_faded.mp3")
    };

    private static MediaPlayer? _player; // 惰性创建：仅在真正播放/读取播放状态时初始化媒体栈
    private static double _volume = 0.55;
    private static bool _muted;
    private static readonly string?[] Paths = new string?[Tracks.Length];
    private static readonly object[] ExtractLocks = { new(), new() };
    private static readonly object StateGate = new();
    private static readonly object PlayerGate = new();

    private static bool _started;
    private static bool _isPlaying;
    private static bool _isPaused;
    private static bool _pendingPlay;
    private static bool _opening;
    private static int _currentTrack;
    private static double _pendingSeekSeconds = -1;

    /// <summary>播放/暂停/切歌/打开/失败/结束状态变化时在 UI 线程触发。</summary>
    public static event Action? StateChanged;

    public static int CurrentTrack => _currentTrack;
    public static string CurrentTitle => Tracks[_currentTrack].Title;
    public static bool IsPlaying => _isPlaying;
    public static bool IsPaused => _isPaused;
    public static bool HasSource => _opening || _isPlaying || _isPaused;
    public static TimeSpan Position => _player?.Position ?? TimeSpan.Zero;
    public static TimeSpan? Duration =>
        _player is { } p && p.NaturalDuration.HasTimeSpan ? p.NaturalDuration.TimeSpan : null;
    public static double Volume
    {
        get => _player?.Volume ?? _volume;
        set
        {
            _volume = Math.Max(0, Math.Min(1, value));
            if (_player is { } p) p.Volume = _volume;
        }
    }
    public static bool IsMuted
    {
        get => _player?.IsMuted ?? _muted;
        set
        {
            _muted = value;
            if (_player is { } p) p.IsMuted = value;
        }
    }

    /// <summary>首次播放时才创建 WPF MediaPlayer 并挂接事件，未启用音乐时不加载媒体栈。</summary>
    private static MediaPlayer EnsurePlayer()
    {
        if (_player is { } existing) return existing;
        lock (PlayerGate)
        {
            if (_player is { } again) return again;
            var p = new MediaPlayer { Volume = _volume, IsMuted = _muted };
            p.MediaOpened += (_, _) =>
            {
                _opening = false;
                double pendingSeek = _pendingSeekSeconds;
                _pendingSeekSeconds = -1;
                if (pendingSeek > 0)
                {
                    try { p.Position = TimeSpan.FromSeconds(pendingSeek); } catch { /* ignore */ }
                }
                if (_pendingPlay)
                {
                    _pendingPlay = false;
                    p.Play();
                    _isPlaying = true;
                    _isPaused = false;
                }
                StateChanged?.Invoke();
            };
            p.MediaEnded += (_, _) =>
            {
                // 单曲循环：播放中播完自动从头重播
                if (_isPlaying)
                {
                    p.Position = TimeSpan.Zero;
                    p.Play();
                }
            };
            p.MediaFailed += (_, _) =>
            {
                _opening = false;
                _pendingPlay = false;
                _isPlaying = false;
                _isPaused = false;
                StateChanged?.Invoke();
            };
            _player = p;
            return p;
        }
    }

    /// <summary>
    /// 应用启动时异步开始播放默认曲目《嘉豪の小曲完整版》：
    /// 资源解压在后台线程执行（不阻塞 UI 与开机动画首帧），完成后回到 UI 线程 Open/Play。
    /// </summary>
    public static void StartDefaultAsync()
    {
        if (_started) return;
        _started = true;
        var ui = Dispatcher.CurrentDispatcher;
        Task.Run(() =>
        {
            string? p0 = null;
            try
            {
                p0 = EnsureTrack(0);
                EnsureTrack(1); // 预热第二首，切歌零等待
            }
            catch { /* ignore */ }
            ui.BeginInvoke(new Action(() =>
            {
                try
                {
                    if (p0 is null || !File.Exists(p0)) { LoadTrack(0, play: true, keepPausedState: false); return; }
                    OpenPath(0, p0, play: true, keepPausedState: false);
                }
                catch { /* ignore */ }
            }));
        });
    }

    /// <summary>后台解压其余曲目资源（不影响当前播放）。</summary>
    public static void WarmUpOthers()
    {
        for (int i = 0; i < Tracks.Length; i++) EnsureTrack(i);
    }

    /// <summary>仅后台预热两首曲目的解压文件（不创建 MediaPlayer、不播放；供视频开场期间提前准备主界面续播）。</summary>
    public static void PrewarmAsync()
    {
        Task.Run(() =>
        {
            try
            {
                EnsureTrack(0);
                EnsureTrack(1);
            }
            catch { /* ignore */ }
        });
    }

    /// <summary>
    /// 原版手机启动页播放完、切入 Logo 视频前暂停当前曲目（不关闭、不重建），避免与视频内嵌高潮音轨重叠；
    /// 视频结束/跳过后由 StartDefaultAt 从对应位置重新打开续播。
    /// </summary>
    public static void SuspendForVideo()
    {
        try
        {
            if (_player is { } p) p.Pause();
        }
        catch { /* ignore */ }
        _pendingPlay = false;
        _opening = false;
        _isPlaying = false;
        _isPaused = true;
        StateChanged?.Invoke();
    }

    /// <summary>
    /// 视频开场结束（自然播完或跳过）后，从指定秒数无缝续播默认曲目：复用已预热文件，
    /// MediaOpened 后先定位到 offset 再 Play，保证主界面背景音乐与开场视频音轨衔接。
    /// </summary>
    public static bool StartDefaultAt(double offsetSeconds, bool play = true)
    {
        string? path = EnsureTrack(0);
        if (path is null) return false;
        _started = true;
        return OpenPath(0, path, play: play, keepPausedState: false, seekSeconds: offsetSeconds);
    }

    private static void ExtractTrack(int index)
    {
        try
        {
            var asm = System.Reflection.Assembly.GetExecutingAssembly();
            string suffix = Tracks[index].ResourceSuffix;
            var name = asm.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
            if (name is null) return;
            var dir = Path.Combine(Path.GetTempPath(), "JiaohaoOS");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, Tracks[index].TempName);
            var part = path + ".part";
            using (var src = asm.GetManifestResourceStream(name)!)
            using (var dst = File.Create(part))
                src.CopyTo(dst);
            File.Move(part, path, overwrite: true);
            Paths[index] = path;
        }
        catch { /* 资源异常时由后续播放兜底记录 */ }
    }

    private static string? EnsureTrack(int index)
    {
        lock (ExtractLocks[index])
        {
            var p = Paths[index];
            if (p is null || !File.Exists(p))
            {
                ExtractTrack(index);
                p = Paths[index];
            }
            return p is not null && File.Exists(p) ? p : null;
        }
    }

    /// <summary>
    /// 加载并（可选）播放指定曲目：
    /// play=true 立即播放（播放中切歌保持播放）；play=false 且 keepPaused=true 保持暂停，
    /// 否则为待播放。播放状态在 MediaOpened 前保持乐观一致，避免 UI 闪烁。
    /// </summary>
    public static bool LoadTrack(int index, bool play, bool keepPausedState)
    {
        if (index < 0 || index >= Tracks.Length) return false;
        var path = EnsureTrack(index);
        if (path is null) return false;
        return OpenPath(index, path, play, keepPausedState);
    }

    private static bool OpenPath(int index, string path, bool play, bool keepPausedState, double seekSeconds = -1)
    {
        _currentTrack = index;
        _opening = true;
        _pendingPlay = play;
        _pendingSeekSeconds = seekSeconds;
        _isPlaying = play;
        _isPaused = play ? false : keepPausedState;

        try
        {
            var player = EnsurePlayer();
            player.Stop();
            player.Close();
            player.Position = TimeSpan.Zero;
            player.Open(new Uri(path, UriKind.Absolute));
        }
        catch
        {
            _opening = false;
            _pendingPlay = false;
            _isPlaying = false;
            _isPaused = false;
            StateChanged?.Invoke();
            return false;
        }
        StateChanged?.Invoke();
        return true;
    }

    /// <summary>播放 / 暂停切换（若尚未加载过曲目则先加载当前曲目并播放）。</summary>
    public static void TogglePlayPause()
    {
        if (!HasSource)
        {
            LoadTrack(_currentTrack, play: true, keepPausedState: false);
            return;
        }
        var player = EnsurePlayer();
        if (_isPlaying)
        {
            player.Pause();
            _isPlaying = false;
            _isPaused = true;
        }
        else
        {
            _pendingPlay = false;
            player.Play();
            _isPlaying = true;
            _isPaused = false;
        }
        StateChanged?.Invoke();
    }

    public static void Seek(double ratio)
    {
        var dur = Duration;
        if (dur is null || dur.Value.TotalSeconds <= 0) return;
        ratio = Math.Max(0, Math.Min(1, ratio));
        EnsurePlayer().Position = TimeSpan.FromSeconds(dur.Value.TotalSeconds * ratio);
    }

    /// <summary>退出应用时关闭并清理临时音频文件。</summary>
    public static void Shutdown()
    {
        lock (StateGate)
        {
            if (_player is { } p)
            {
                try { p.Stop(); p.Close(); } catch { /* ignore */ }
            }
            _isPlaying = false;
            _isPaused = false;
            _opening = false;
            _pendingPlay = false;
            foreach (var path in Paths)
            {
                if (path is null) continue;
                try { File.Delete(path); } catch { /* ignore */ }
            }
        }
    }
}
