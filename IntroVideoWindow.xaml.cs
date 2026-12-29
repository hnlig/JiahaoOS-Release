using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using JiaohaoOS.Services;

namespace JiaohaoOS;

/// <summary>
/// Logo 开场视频播放窗口（赛博故障风暴 5.10 秒无音轨成片）：全屏无边框、流式解码，背景音乐由 MusicService 全程连续播放；
/// 完整播放 5.10s（不接受点击/按键跳过）；解码失败或超时自动触发 Failed 由 App 回退现有实时 WPF 开场；
/// 窗口关闭即 Stop/Close/释放 MediaElement，避免媒体栈常驻内存。
/// </summary>
public partial class IntroVideoWindow : Window
{
    public event Action? Finished;
    public event Action? Failed;
    public event Action? Opened;

    public bool Skipped { get; private set; }
    public double PositionSeconds { get; private set; }

    private bool _opened;
    private bool _finished;
    private bool _failed;
    private bool _closed;
    private readonly DispatcherTimer _timeout = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(8.0) };

    public IntroVideoWindow()
    {
        InitializeComponent();
        _timeout.Tick += (_, _) => Fail("open-timeout");
    }

    /// <summary>后台准备视频文件并开始播放；必须在 Show() 之后调用（成片无音轨，仅画面；背景音乐由 MusicService 连续播放）。</summary>
    public async Task StartAsync()
    {
        PositionSeconds = 0;
        try { Video.IsMuted = true; } catch { /* ignore */ }
        _timeout.Start();
        string? path = await IntroVideoService.EnsureVideoAsync();
        if (_closed || _failed || _finished) return;
        if (string.IsNullOrEmpty(path))
        {
            Fail("prepare-failed");
            return;
        }
        try
        {
            // LoadedBehavior=Manual：赋值 Source 后需立刻 Play 才会真正打开媒体管线（MediaOpened 随后触发）
            Video.Source = new Uri(path, UriKind.Absolute);
            Video.Play();
        }
        catch
        {
            Fail("source-failed");
        }
    }

    private void OnMediaOpened(object? sender, RoutedEventArgs e)
    {
        if (_closed || _failed || _finished) return;
        _opened = true;
        _timeout.Stop();
        try
        {
            Video.IsMuted = true;
            Video.Position = TimeSpan.Zero;
            Video.Play();
        }
        catch
        {
            Fail("play-failed");
            return;
        }
        try { Opened?.Invoke(); }
        catch { /* ignore */ }
    }

    private void OnMediaEnded(object? sender, RoutedEventArgs e)
    {
        if (_finished || _failed || _closed) return;
        PositionSeconds = IntroVideoService.VideoDurationSeconds;
        Finish(skipped: false);
    }

    private void OnMediaFailed(object? sender, ExceptionRoutedEventArgs e)
    {
        Fail("media-failed");
    }

    private void Finish(bool skipped)
    {
        if (_finished || _failed || _closed) return;
        _finished = true;
        _timeout.Stop();
        Skipped = skipped;
        if (skipped)
        {
            try
            {
                if (_opened)
                {
                    double pos = Video.Position.TotalSeconds;
                    if (!double.IsNaN(pos) && pos >= 0) PositionSeconds = Math.Min(IntroVideoService.VideoDurationSeconds, pos);
                }
                // 跳过后冻结当前画面（无声成片，不受背景音乐影响）
                if (_opened) Video.Pause();
            }
            catch { /* ignore */ }
        }
        try { Finished?.Invoke(); }
        catch { /* 由 App 侧兜底 */ }
    }

    private void Fail(string reason)
    {
        if (_failed || _finished || _closed) return;
        _failed = true;
        _timeout.Stop();
        try { Video.Stop(); } catch { /* ignore */ }
        try { Video.Close(); } catch { /* ignore */ }
        try { Video.Source = null; } catch { /* ignore */ }
        _ = reason;
        try { Failed?.Invoke(); }
        catch { /* ignore */ }
    }

    /// <summary>
    /// 自然播完后释放媒体栈（Stop/Close/Source=null）但保留窗口充当黑色遮罩，直到主界面显示并淡出完成再关闭，
    /// 避免关闭最后一个窗口后主界面尚未就绪造成的空窗/自动退出；同时先释放解码内存再构建主界面。
    /// </summary>
    public void ReleaseMediaKeepWindow()
    {
        if (_closed) return;
        _timeout.Stop();
        try { Video.Stop(); } catch { /* ignore */ }
        try { Video.Close(); } catch { /* ignore */ }
        try { Video.Source = null; } catch { /* ignore */ }
        try
        {
            Video.Visibility = Visibility.Collapsed;
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x02, 0x03, 0x06));
        }
        catch { /* ignore */ }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _closed = true;
        _timeout.Stop();
        try { Video.Stop(); } catch { /* ignore */ }
        try { Video.Close(); } catch { /* ignore */ }
        try { Video.Source = null; } catch { /* ignore */ }
    }
}
