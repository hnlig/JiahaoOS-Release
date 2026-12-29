using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using JiaohaoOS.Services;

namespace JiaohaoOS;

/// <summary>MVP 结算视频播放窗口：《梦的翅膀》MV（1280×720 / 30fps / 22.85s，H.264 + AAC，Stretch=Uniform 自适应横竖屏），
/// 模态全屏覆盖播放，带进度条拖动、播放/暂停/重播与 Esc 关闭；关闭立即释放 MediaElement，背景音乐由主窗口暂停/恢复。</summary>
public partial class MvpVideoWindow : Window
{
    private readonly DispatcherTimer _tick = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly DispatcherTimer _timeout = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(8.0) };
    private bool _opened, _playing, _ended, _failed, _closed, _dragging;
    private double _duration;

    public MvpVideoWindow()
    {
        InitializeComponent();
        _tick.Tick += (_, _) => UpdateProgress();
        _timeout.Tick += (_, _) => Fail("打开超时");
        Loaded += async (_, _) =>
        {
            _timeout.Start();
            string? path = await MvpVideoService.EnsureVideoAsync();
            if (_closed || _failed) return;
            if (string.IsNullOrEmpty(path)) { Fail("视频资源准备失败"); return; }
            try
            {
                Player.Source = new Uri(path, UriKind.Absolute);
                Player.Play(); // LoadedBehavior=Manual：赋值 Source 后需 Play 才开始打开媒体管线
            }
            catch { Fail("视频打开失败"); }
        };
    }

    private void OnMediaOpened(object? sender, RoutedEventArgs e)
    {
        if (_closed || _failed) return;
        _opened = true;
        _ended = false;
        _timeout.Stop();
        _duration = Player.NaturalDuration.HasTimeSpan ? Player.NaturalDuration.TimeSpan.TotalSeconds : 22.85;
        try { Player.Volume = 1.0; Player.IsMuted = false; Player.Play(); } catch { /* ignore */ }
        _playing = true;
        BtnPlayPause.Content = "暂停";
        LoadingBox.Visibility = Visibility.Collapsed;
        _tick.Start();
        UpdateProgress();
    }

    private void OnMediaEnded(object? sender, RoutedEventArgs e)
    {
        _playing = false;
        _ended = true;
        _tick.Stop();
        BtnPlayPause.Content = "重播";
        UpdateProgress();
    }

    private void OnMediaFailed(object? sender, ExceptionRoutedEventArgs e) => Fail("解码失败（缺少 H.264/AAC 解码器或文件损坏）");

    private void Fail(string reason)
    {
        if (_failed || _closed) return;
        _failed = true;
        _timeout.Stop();
        _tick.Stop();
        try { Player.Stop(); } catch { /* ignore */ }
        try { Player.Close(); } catch { /* ignore */ }
        try { Player.Source = null; } catch { /* ignore */ }
        try
        {
            LoadingBox.Visibility = Visibility.Visible;
            LoadingText.Text = $"无法播放《梦的翅膀》：{reason}。按 Esc 关闭";
        }
        catch { /* ignore */ }
    }

    private void UpdateProgress()
    {
        if (!_opened || _duration <= 0) return;
        double pos = 0;
        try { pos = Player.Position.TotalSeconds; } catch { /* ignore */ }
        if (double.IsNaN(pos) || pos < 0) pos = 0;
        if (pos > _duration) pos = _duration;
        double w = Track.ActualWidth;
        if (w > 0) Fill.Width = Math.Max(0, Math.Min(w, w * (pos / _duration)));
        TimeText.Text = $"{FormatTime(pos)} / {FormatTime(_duration)}";
    }

    private static string FormatTime(double sec)
    {
        int s = Math.Max(0, (int)Math.Round(sec));
        return $"{s / 60:D2}:{s % 60:D2}";
    }

    private double Duration => _duration > 0 ? _duration : (Player.NaturalDuration.HasTimeSpan ? Player.NaturalDuration.TimeSpan.TotalSeconds : 0);

    private void SeekTo(double seconds)
    {
        if (!_opened || _closed || _failed) return;
        double dur = Duration;
        if (dur <= 0) return;
        seconds = Math.Max(0, Math.Min(dur, seconds));
        try { Player.Position = TimeSpan.FromSeconds(seconds); } catch { /* ignore */ }
        if (_ended && seconds < dur - 0.1)
        {
            _ended = false;
            BtnPlayPause.Content = "播放";
        }
        UpdateProgress();
    }

    private void TogglePlay()
    {
        if (!_opened || _closed || _failed) return;
        if (_ended) { Replay(); return; }
        try
        {
            if (_playing)
            {
                Player.Pause();
                _playing = false;
                BtnPlayPause.Content = "播放";
            }
            else
            {
                Player.Play();
                _playing = true;
                BtnPlayPause.Content = "暂停";
            }
        }
        catch { /* ignore */ }
    }

    private void Replay()
    {
        if (!_opened || _closed || _failed) return;
        try
        {
            Player.Position = TimeSpan.Zero;
            Player.Play();
            _playing = true;
            _ended = false;
            BtnPlayPause.Content = "暂停";
            _tick.Start();
            UpdateProgress();
        }
        catch { /* ignore */ }
    }

    private void OnPlayPauseClick(object sender, RoutedEventArgs e) => TogglePlay();
    private void OnReplayClick(object sender, RoutedEventArgs e) => Replay();
    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
    private void OnVideoClick(object sender, MouseButtonEventArgs e) => TogglePlay();

    private void OnTrackDown(object sender, MouseButtonEventArgs e)
    {
        if (!_opened) return;
        _dragging = true;
        Track.CaptureMouse();
        SeekFromX(e.GetPosition(Track).X);
        e.Handled = true;
    }

    private void OnTrackMove(object sender, MouseEventArgs e)
    {
        if (_dragging && (e.LeftButton == MouseButtonState.Pressed || Track.IsMouseCaptured))
            SeekFromX(e.GetPosition(Track).X);
    }

    private void OnTrackUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        if (Track.IsMouseCaptured) Track.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void OnTrackLost(object sender, MouseEventArgs e) => _dragging = false;

    private void SeekFromX(double x)
    {
        double dur = Duration;
        double w = Track.ActualWidth;
        if (dur <= 0 || w <= 0) return;
        SeekTo(Math.Max(0, Math.Min(1, x / w)) * dur);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; Close(); }
        else if (e.Key == Key.Space) { e.Handled = true; TogglePlay(); }
        else if (e.Key == Key.Left) { e.Handled = true; SeekTo(Player.Position.TotalSeconds - 5.0); }
        else if (e.Key == Key.Right) { e.Handled = true; SeekTo(Player.Position.TotalSeconds + 5.0); }
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e) => UpdateProgress();

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _closed = true;
        _tick.Stop();
        _timeout.Stop();
        try { Player.Stop(); } catch { /* ignore */ }
        try { Player.Close(); } catch { /* ignore */ }
        try { Player.Source = null; } catch { /* ignore */ }
    }
}
