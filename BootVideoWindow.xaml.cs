using System.Windows;
using System.Windows.Threading;
using JiaohaoOS.Services;

namespace JiaohaoOS;

/// <summary>
/// 原版手机开机页成片窗口（2.467s 无音轨离线成片，完整播放、不接受点击/按键跳过）：
/// 打开媒体后先停在第 0 帧并抛出 Opened，由 App 控制与掌纹页的 0.62s 交叉淡入后再 Resume 播放，确保整段动画可见；
/// 播完停在末帧作为 Logo 视频淡入的遮罩，待 Logo 覆盖后由 App 关闭并释放媒体栈。解码失败/超时触发 Failed 回退实时 BootCanvas。
/// </summary>
public partial class BootVideoWindow : Window
{
    public event Action? Opened;
    public event Action? Finished;
    public event Action? Failed;

    private readonly DispatcherTimer _timeout = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(8.0) };
    private bool _finished, _failed, _closed;

    public BootVideoWindow()
    {
        InitializeComponent();
        _timeout.Tick += (_, _) => Fail();
    }

    public async Task StartAsync()
    {
        _timeout.Start();
        string? path = await BootVideoService.EnsureVideoAsync();
        if (_closed || _failed || _finished) return;
        if (string.IsNullOrEmpty(path)) { Fail(); return; }
        try
        {
            Player.Source = new Uri(path, UriKind.Absolute);
            Player.Play(); // 先打开媒体管线（MediaOpened 后立即暂停在第 0 帧，等待宿主发起播放）
        }
        catch { Fail(); }
    }

    /// <summary>宿主淡入开始时调用：从第 0 帧完整播放开机动画。</summary>
    public void Resume()
    {
        if (_closed || _failed || _finished) return;
        try
        {
            Player.IsMuted = true;
            Player.Volume = 0;
            Player.Position = TimeSpan.Zero;
            Player.Play();
        }
        catch { Fail(); }
    }

    private void OnMediaOpened(object? sender, RoutedEventArgs e)
    {
        if (_closed || _failed || _finished) return;
        _timeout.Stop();
        try
        {
            Player.IsMuted = true;
            Player.Volume = 0;
            Player.Pause();
            Player.Position = TimeSpan.Zero;
        }
        catch { /* ignore */ }
        try { Opened?.Invoke(); } catch { /* ignore */ }
    }

    private void OnMediaEnded(object? sender, RoutedEventArgs e)
    {
        if (_closed || _failed || _finished) return;
        _finished = true;
        _timeout.Stop();
        try { Player.Pause(); } catch { /* ignore */ } // 停在末帧作为遮罩
        try { Finished?.Invoke(); } catch { /* App 侧已兜底 */ }
    }

    private void OnMediaFailed(object? sender, ExceptionRoutedEventArgs e) => Fail();

    private void Fail()
    {
        if (_closed || _failed || _finished) return;
        _failed = true;
        _timeout.Stop();
        try { Player.Stop(); } catch { /* ignore */ }
        try { Player.Close(); } catch { /* ignore */ }
        try { Player.Source = null; } catch { /* ignore */ }
        try { Failed?.Invoke(); } catch { /* ignore */ }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _closed = true;
        _timeout.Stop();
        try { Player.Stop(); } catch { /* ignore */ }
        try { Player.Close(); } catch { /* ignore */ }
        try { Player.Source = null; } catch { /* ignore */ }
    }
}
