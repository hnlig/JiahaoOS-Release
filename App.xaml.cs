using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using JiaohaoOS.Services;

namespace JiaohaoOS;

public partial class App : Application
{
    private MainWindow? _main;
    private SplashWindow? _splash;
    private BootWindow? _boot;
    private PalmVideoWindow? _palm;
    private IntroVideoWindow? _video;
    private BootVideoWindow? _bootV;
    private PalmLiveWindow? _palmLive;
    private bool _bootVDirect;
    private bool _transitioning;
    private bool _noBoot;
    private bool _noPalm;
    private bool _mainShown;
    private bool _useVideo;
    private bool _videoDirect;
    private string? _introMarker;

    protected override void OnStartup(StartupEventArgs e)
    {
        // 离线录屏模式：--render-boot <outDir> [width height from to]，用同一份 BootCanvas 逐帧渲染可编码为本地成片
        if (TryRunOfflineRender(e.Args)) { Shutdown(); return; }

        // 单实例保护：避免误触启动多个全屏窗口造成资源叠加
        var mutexName = "Local\\JiaohaoOS.SingleInstance";
        var owned = false;
        try
        {
            _singleInstance = new System.Threading.Mutex(true, mutexName, out owned);
        }
        catch (System.Threading.AbandonedMutexException)
        {
            owned = true;
        }

        if (!owned)
        {
            MessageBox.Show("Jiaohao OS 已在运行中。", "Jiaohao OS", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            LogError(args.Exception);
            // 开场动画期间发生托管异常：不退出，自动跳过开场并进入主界面
            if (!_mainShown && TryRecoverFromIntroFailure())
            {
                args.Handled = true;
                return;
            }
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) LogError(ex);
        };

        // ===== 低配置 / 安全模式 / 软件渲染探测（仅调低帧率或走应急恢复，不改视觉设计） =====
        string localDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JiaohaoOS");
        _introMarker = Path.Combine(localDir, "intro.lock");
        // 仅显式 --safe-mode / 环境变量才跳过开场；残留的 intro.lock 不再跳过或降级开场——始终完整播放掌纹/开机/Logo 动画
        bool safeMode = e.Args.Any(a => a.Equals("--safe-mode", StringComparison.OrdinalIgnoreCase))
            || Environment.GetEnvironmentVariable("JIAHAO_SAFE") == "1";
        bool softRender = safeMode
            || e.Args.Any(a => a.Equals("--software-render", StringComparison.OrdinalIgnoreCase))
            || Environment.GetEnvironmentVariable("JIAHAO_RENDER") == "software";
        bool lowSpec = safeMode
            || IsLowSpecHardware()
            || e.Args.Any(a => a.Equals("--low-spec", StringComparison.OrdinalIgnoreCase))
            || Environment.GetEnvironmentVariable("JIAHAO_LOW_SPEC") == "1"
            || IsLowGraphicsTier();
        Environment.SetEnvironmentVariable("JIAHAO_SAFE_MODE", safeMode ? "1" : "0");
        if (e.Args.Any(a => a.Equals("--no-skip", StringComparison.OrdinalIgnoreCase)))
            Environment.SetEnvironmentVariable("JIAHAO_NO_SKIP", "1");
        Environment.SetEnvironmentVariable("JIAHAO_LOW_SPEC", lowSpec ? "1" : "0");
        if (softRender)
        {
            // 必须在创建任何窗口之前设置：规避老旧显卡/虚拟机驱动在分层与动画渲染时崩溃
            try { System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly; }
            catch { /* ignore */ }
        }

        base.OnStartup(e);

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        bool noSplash = e.Args.Any(a => a.Equals("--no-splash", StringComparison.OrdinalIgnoreCase));
        _noBoot = e.Args.Any(a => a.Equals("--no-boot", StringComparison.OrdinalIgnoreCase));
        _noPalm = e.Args.Any(a => a.Equals("--no-palm", StringComparison.OrdinalIgnoreCase));

        // 开场结构：掌纹登录页（待机锁定帧 → 按下后播 5.0s 离线成片完成掌纹识别与验证 → 验证通过才解锁）→ 原版手机开机页（2.45 s，极光/星尘，完整播放不可跳过）
        // → 0.62 s 渐入赛博故障风暴 Logo 视频（5.10 s，完整播放不可跳过）→ 主界面。
        // 掌纹页与 Logo 页同为视频播放，风格分别为冷青掌纹认证 / 高燃故障风暴 / 原版清冷极光，刻意互不相同；
        // --no-palm 跳过掌纹页，--no-boot 跳过开机页，--classic-intro / --no-video 或视频解码失败/超时回退原版实时 WPF 动画。
        bool classicIntro = e.Args.Any(a => a.Equals("--classic-intro", StringComparison.OrdinalIgnoreCase)
                                            || a.Equals("--no-video", StringComparison.OrdinalIgnoreCase))
            || Environment.GetEnvironmentVariable("JIAHAO_CLASSIC_INTRO") == "1"
            || Environment.GetEnvironmentVariable("JIAHAO_VIDEO") == "0";
        _useVideo = !noSplash && !safeMode && !classicIntro;

        // 音乐策略（用户确认）：不切歌、不定位高潮——应用启动即由 MusicService 从 00:00 连续播放默认曲目
        // 《嘉豪の小曲完整版》，贯穿原版开机页 → 赛博 Logo 视频（无音轨成片，纯画面）→ 主界面全程不断；
        // 用户仍可在合成器手动切曲/暂停；--no-bgm 时不自动播放背景音乐。
        bool noBgm = e.Args.Any(a => a.Equals("--no-bgm", StringComparison.OrdinalIgnoreCase));
        if (!noBgm) MusicService.StartDefaultAsync();

        // 安全模式（手动 --safe-mode、上次开场崩溃自动恢复）：跳过开场直入主界面 + 软件渲染
        if (noSplash || safeMode)
        {
            ClearIntroMarker();
            EnterMainDirect();
            return;
        }

#if VARIANT_CORE
        // 仅含软件内部程序：无掌纹/开机/Logo 开场，直接进入主界面
        ClearIntroMarker();
        EnterMainDirect();
        return;
#endif
#if VARIANT_PALM_BOOT && INTRO_CODE
        StartPalmLiveStage(toLogo: false);
        return;
#endif
#if VARIANT_PALM_LOGO && INTRO_CODE
        StartPalmLiveStage(toLogo: true);
        return;
#endif
#if (VARIANT_PALM_BOOT || VARIANT_PALM_LOGO) && INTRO_VIDEO
        StartPalmStage();
        return;
#endif

        if (_useVideo && _noBoot)
        {
            if (!_noPalm)
            {
                StartPalmStage();
                return;
            }
            StartLogoVideoStage(direct: true);
            return;
        }
        if (!_noPalm)
        {
            StartPalmStage();
            return;
        }
        // 默认/经典均先播原版手机开机页（--no-boot + 经典则直接原版 Logo 动画）
        if (_noBoot) StartSplashStage();
        else StartBootStage();
    }


    /// <summary>离线逐帧渲染原版开机页（供本机录制成 boot.mp4，旧电脑只做 H.264 解码播放）。</summary>
    private static bool TryRunOfflineRender(string[] args)
    {
        if (!args.Any(a => a.Equals("--render-boot", StringComparison.OrdinalIgnoreCase))) return false;
        var nums = args.Where(a => !a.StartsWith("--")).ToArray();
        string outDir = nums.Length > 0 ? nums[0] : "frames_boot";
        int width = nums.Length > 1 ? int.Parse(nums[1], System.Globalization.CultureInfo.InvariantCulture) : 2560;
        int height = nums.Length > 2 ? int.Parse(nums[2], System.Globalization.CultureInfo.InvariantCulture) : 1440;
        int from = nums.Length > 3 ? int.Parse(nums[3], System.Globalization.CultureInfo.InvariantCulture) : 0;
        int to = nums.Length > 4 ? int.Parse(nums[4], System.Globalization.CultureInfo.InvariantCulture) : -1;
        const int fps = 30;
        int total = (int)Math.Round(Controls.BootCanvas.TotalSeconds * fps);
        if (to < 0 || to > total) to = total;
        Directory.CreateDirectory(outDir);
        double scale = width / 1920.0;
        double dpi = 96.0 * scale;
        double dipDpi = dpi / 96.0;
        var canvas = new Controls.BootCanvas { Width = 1920, Height = 1080 };
        canvas.Measure(new Size(1920, 1080));
        canvas.Arrange(new Rect(0, 0, 1920, 1080));
        var rtb = new RenderTargetBitmap(width, height, dpi, dpi, PixelFormats.Pbgra32);
        for (int i = from; i < to; i++)
        {
            double t = i / (double)fps;
            var dv = new System.Windows.Media.DrawingVisual();
            using (var dc = dv.RenderOpen()) canvas.RenderOfflineFrame(dc, t, dipDpi);
            rtb.Clear();
            rtb.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = File.Create(Path.Combine(outDir, $"f{i:D4}.png"));
            enc.Save(fs);
        }
        return true;
    }

    // ---------- 第零段：独立掌纹登录页（待机锁定 → 按下开始识别 → 成片验证通过后自动解锁进入原版开机页） ----------
    private void StartPalmStage()
    {
        MarkIntroStarted();
        var palm = new PalmVideoWindow();
        _palm = palm;
        palm.Verified += OnPalmConfirmed;
        palm.Show();
        _ = palm.PrepareAsync();
        // 掌纹待机期间后台预热开机成片 / Logo 成片缓存（只落盘不打开媒体管线），
        // 避免解锁后转场时才临时解压内嵌 MP4 造成首帧等待或卡顿；缓存命中时仅一次长度校验，近乎零开销。
        if (_useVideo)
        {
            _ = Task.Run(async () =>
            {
                try { await BootVideoService.EnsureVideoAsync(); } catch { /* ignore */ }
                try { await IntroVideoService.EnsureVideoAsync(); } catch { /* ignore */ }
            });
        }
    }

    /// <summary>掌纹验证通过：掌纹画面作为不透明遮罩，下一阶段在其上方 0.62 s 交叉淡入，完成后再关闭掌纹窗（全程无空窗）。</summary>
    private void OnPalmConfirmed()
    {
        if (_transitioning || _mainShown) return;
        var palm = _palm;
        if (palm is null) return;
        palm.Verified -= OnPalmConfirmed;

        // 默认流程：开机页（默认优先离线成片 boot.mp4，须完整播放；成片失败/经典模式回退原版实时 BootCanvas）
        // 在掌纹窗上方 0→1 淡入，淡入完成后关闭掌纹窗
        if (!_noBoot)
        {
#if VARIANT_PALM_LOGO
            if (_useVideo) { StartLogoVideoStage(direct: false); return; }
            StartLiveBootOverPalm();
            return;
#else
            if (_useVideo) { StartBootVideoStage(direct: false); return; }
            StartLiveBootOverPalm();
            return;
#endif
        }

        // --no-boot + 视频模式：跳过原版开机页，掌纹窗留在底层作遮罩，Logo 视频首帧到达后 0→1 淡入覆盖并在完成时关闭掌纹窗
        if (_useVideo)
        {
            StartLogoVideoStage(direct: false);
            return;
        }

        // --no-boot + 经典模式：Splash 以 0→1 淡入覆盖掌纹窗
        var splash = new SplashWindow();
        _splash = splash;
        splash.Finished += OnSplashFinished;
        splash.Opacity = 0;
        splash.Show();
        splash.StartAnimation();
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(620))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        };
        fade.Completed += (_, _) =>
        {
            try
            {
                splash.BeginAnimation(UIElement.OpacityProperty, null);
                splash.Opacity = 1;
            }
            catch { /* ignore */ }
            ClosePalm();
        };
        splash.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    // ---------- 第一段（默认成片方案）：原版手机开机页离线成片 boot.mp4（2.467s，完整播放，不可跳过） ----------
    private void StartBootVideoStage(bool direct)
    {
        MarkIntroStarted();
        _bootVDirect = direct;
        var bv = new BootVideoWindow();
        _bootV = bv;
        bv.Opened += OnBootVideoOpened;
        bv.Finished += OnBootVideoFinished;
        bv.Failed += OnBootVideoFailed;
        if (!direct) bv.Opacity = 0;
        bv.Show();
        _ = bv.StartAsync();
    }

    /// <summary>开机成片首帧就绪：从第 0 帧开始播放；有掌纹遮罩时 0→1 淡入（0.62s），淡入完成后关闭掌纹窗。</summary>
    private void OnBootVideoOpened()
    {
        var bv = _bootV;
        if (bv is null || _transitioning || _mainShown) return;
        bv.Opened -= OnBootVideoOpened;
        if (_bootVDirect)
        {
            try { bv.Opacity = 1; } catch { /* ignore */ }
            try { bv.Resume(); } catch { /* ignore */ }
            return;
        }
        bv.Opacity = 0;
        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(620))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        };
        fadeIn.Completed += (_, _) =>
        {
            try
            {
                bv.BeginAnimation(UIElement.OpacityProperty, null);
                bv.Opacity = 1;
            }
            catch { /* ignore */ }
            ClosePalm();
        };
        bv.BeginAnimation(UIElement.OpacityProperty, fadeIn);
        try { bv.Resume(); } catch { /* ignore */ }
    }

    /// <summary>开机成片自然播完：末帧保留作遮罩，Logo 成片在其上 0.62s 淡入，淡入完成后关闭开机成片窗释放媒体栈。</summary>
    private void OnBootVideoFinished()
    {
        if (_transitioning || _mainShown) return;
        var bv = _bootV;
        if (bv is null) return;
        try { bv.Finished -= OnBootVideoFinished; } catch { /* ignore */ }
        ClosePalm(); // 兜底：正常已在淡入完成时关闭
#if VARIANT_PALM_BOOT
        BeginRevealMain(bv);
#else
        if (_useVideo) StartLogoVideoStage(direct: false);
#endif
    }

    /// <summary>开机成片解码失败/超时：回退原版实时 BootCanvas（仍完整播放，不跳过开场）。</summary>
    private void OnBootVideoFailed()
    {
        var bv = _bootV;
        _bootV = null;
        if (bv is not null)
        {
            try { bv.Opened -= OnBootVideoOpened; } catch { /* ignore */ }
            try { bv.Finished -= OnBootVideoFinished; } catch { /* ignore */ }
            try { bv.Failed -= OnBootVideoFailed; } catch { /* ignore */ }
            try { bv.Close(); } catch { /* ignore */ }
        }
        if (_transitioning || _mainShown) return;
        if (!_noBoot)
        {
            if (_palm is not null) StartLiveBootOverPalm();
            else
            {
                ClosePalm();
                StartLiveBootStage();
            }
            return;
        }
        if (_useVideo) StartLogoVideoStage(direct: _palm is null);
        else StartSplashStage();
    }

    // ---------- 代码版掌纹解锁（WPF 实时绘制，无视频文件） ----------
    private void StartPalmLiveStage(bool toLogo)
    {
        MarkIntroStarted();
        var pw = new PalmLiveWindow();
        _palmLive = pw;
        pw.Verified += () =>
        {
            if (_transitioning || _mainShown) return;
            var p = _palmLive;
            _palmLive = null;
            if (toLogo) StartSplashStage();
            else StartLiveBootStage();
            try { p?.Close(); } catch { /* ignore */ }
        };
        pw.Show();
        pw.Start();
    }

    private void StartLiveBootOverPalm()
    {
        MarkIntroStarted();
        var boot = new BootWindow();
        _boot = boot;
        boot.Finished += OnBootFinished;
        boot.Opacity = 0;
        boot.Show();
        boot.StartAnimation();
        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(620))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        };
        fadeIn.Completed += (_, _) =>
        {
            try
            {
                boot.BeginAnimation(UIElement.OpacityProperty, null);
                boot.Opacity = 1;
            }
            catch { /* ignore */ }
            ClosePalm();
        };
        boot.BeginAnimation(UIElement.OpacityProperty, fadeIn);
    }

    private void CloseBootVideo()
    {
        var bv = _bootV;
        _bootV = null;
        if (bv is null) return;
        try { bv.Opened -= OnBootVideoOpened; } catch { /* ignore */ }
        try { bv.Finished -= OnBootVideoFinished; } catch { /* ignore */ }
        try { bv.Failed -= OnBootVideoFailed; } catch { /* ignore */ }
        try { bv.Close(); } catch { /* ignore */ }
    }

    private void ClosePalm()
    {
        var palm = _palm;
        _palm = null;
        if (palm is null) return;
        try { palm.Verified -= OnPalmConfirmed; } catch { /* ignore */ }
        try { palm.Close(); } catch { /* ignore */ }
    }

    // ---------- 第二段（默认方案）：赛博故障风暴 Logo 视频（5.10s，流式解码，音画同一文件严格同步） ----------
    private void StartLogoVideoStage(bool direct)
    {
        MarkIntroStarted();
        _videoDirect = direct;
        var video = new IntroVideoWindow();
        _video = video;
        video.Finished += OnVideoFinished;
        video.Failed += OnVideoFailed;
        video.Opened += OnVideoOpened;
        if (!direct) video.Opacity = 0;
        video.Show();
        _ = video.StartAsync();
    }

    /// <summary>视频打开首帧：原版 Boot 在底层保持不透明，视频 0→1（0.62s）交叉淡入覆盖并同步开声；直接模式立即显示。</summary>
    private void OnVideoOpened()
    {
        var video = _video;
        if (video is null || _transitioning || _mainShown) return;
        video.Opened -= OnVideoOpened;
        if (_videoDirect)
        {
            video.Opacity = 1;
            return;
        }
        // 背景音乐保持连续播放（Logo 成片无音轨，无需暂停/重启/定位）
        var boot = _boot;
        video.Opacity = 0;
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(620))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        };
        fade.Completed += (_, _) =>
        {
            try { boot?.Close(); } catch { /* ignore */ }
            if (ReferenceEquals(_boot, boot)) _boot = null;
            CloseBootVideo();
            ClosePalm();
            try
            {
                video.BeginAnimation(UIElement.OpacityProperty, null);
                video.Opacity = 1;
            }
            catch { /* ignore */ }
            // 原版开机页已收起：仅执行轻量非阻塞 1 代 GC 回收其托管绘制缓存；
            // 不在此处 SetProcessWorkingSetSize（播放中强收缩会导致解码页被换出后重复缺页，反而抬高内存/CPU峰值）。
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                try { GC.Collect(1, GCCollectionMode.Optimized, blocking: false, compacting: false); } catch { /* ignore */ }
            }));
        };
        video.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    private void DetachVideo(IntroVideoWindow video)
    {
        video.Finished -= OnVideoFinished;
        video.Failed -= OnVideoFailed;
        video.Opened -= OnVideoOpened;
    }

    private void OnVideoFinished()
    {
        if (_transitioning || _mainShown) return;
        var video = _video;
        if (video is null) return;
        DetachVideo(video);

        double pos = Math.Max(0, Math.Min(IntroVideoService.VideoDurationSeconds, video.PositionSeconds));
        // 背景音乐由 MusicService 从启动起连续播放，不切歌/不重开/不跳高潮——主界面直接继承当前播放进度。
        // 防自动退出关键：不再「关闭视频窗口后再建主界面」——关闭最后一个窗口与创建新窗口之间若发生任何异常/时序问题会退出或黑屏。
        // 自然播完（末帧已黑）：先释放媒体栈但保留窗口作黑色遮罩 → 显示主界面并淡入 → 主界面可见后再关闭遮罩窗口。
        bool naturalBlackTail = !video.Skipped && pos >= IntroVideoService.VideoDurationSeconds - 0.15;
        if (naturalBlackTail)
        {
            try { video.ReleaseMediaKeepWindow(); } catch { /* ignore */ }
            // 解码已停止且视频窗只剩黑色遮罩：此时非阻塞回收媒体栈并收缩工作集不会导致解码缺页抖动，
            // 可在构建主界面前先腾出内存；遮罩窗仍保持可见，主界面稳定淡入后再关闭，避免空窗/自动退出。
            try { JiaohaoOS.MainWindow.ReleaseSplashMemoryNonBlocking(); } catch { /* ignore */ }
        }
        // 极早期跳过（视频尚未淡入）时先收起未参与淡入的原版开机页并确保遮罩可见
        if (!naturalBlackTail && _boot is not null && video.Opacity < 0.05)
        {
            var boot = _boot;
            _boot = null;
            try { boot.Close(); } catch { /* ignore */ }
            try { video.BeginAnimation(UIElement.OpacityProperty, null); video.Opacity = 1; } catch { /* ignore */ }
        }
        // 始终保持至少一个可见遮罩直到主界面淡入完成：ShutdownMode 仍为 OnExplicitShutdown，主窗可见后再切 OnMainWindowClose
        _video = video;
        BeginRevealMain(video);
    }

    private void OnVideoFailed()
    {
        if (_transitioning || _mainShown) return;
        var video = _video;
        _video = null;
        var boot = _boot;
        _boot = null;
        if (video is not null) DetachVideo(video);
        // 应急兜底：先把原版实时 Logo 动画（SplashCanvas）顶上来并显示，再关闭失败的视频/原版开机页，全程无空窗
        ClosePalm();
        CloseBootVideo();
        StartSplashStage();
        if (video is not null) { try { video.Close(); } catch { /* ignore */ } }
        if (boot is not null) { try { boot.Close(); } catch { /* ignore */ } }
    }

    /// <summary>低配置判定：≤2 逻辑核或物理内存 ≤ 8.5 GB（覆盖核显 + 8GB 老机；仅降帧率上限/自适应让帧，不删减视觉效果）。</summary>
    private static bool IsLowSpecHardware()
    {
        try
        {
            if (Environment.ProcessorCount <= 2) return true;
            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (!GlobalMemoryStatusEx(ref mem)) return false;
            return mem.ullTotalPhys <= 8L * 1024 * 1024 * 1024 + 512L * 1024 * 1024;
        }
        catch { return false; }
    }

    /// <summary>
    /// 低配显卡/核显环境判定：WPF 渲染层级低于 2（无完整硬件加速，常见于老旧核显/虚拟显卡/远程桌面），
    /// 自动进入低配帧率与粒子减半策略，避免开场与主界面卡顿（视觉设计与功能不变）。
    /// </summary>
    private static bool IsLowGraphicsTier()
    {
        try { return (RenderCapability.Tier >> 16) < 2; }
        catch { return false; }
    }

    private void EnterMainDirect()
    {
        EnsureMain();
        _main!.Show();
        _mainShown = true;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
    }

    private void EnsureMain()
    {
        if (_main is not null) return;
        _main = new MainWindow();
        MainWindow = _main;
    }

    private void MarkIntroStarted()
    {
        try
        {
            if (_introMarker is null) return;
            var dir = Path.GetDirectoryName(_introMarker);
            if (dir is not null) Directory.CreateDirectory(dir);
            File.WriteAllText(_introMarker, DateTime.Now.ToString("s"));
        }
        catch { /* ignore */ }
    }

    private void ClearIntroMarker()
    {
        try
        {
            if (_introMarker is not null && File.Exists(_introMarker)) File.Delete(_introMarker);
        }
        catch { /* ignore */ }
    }

    // ---------- 第一段：手机开机风格启动页「Jiahao OS」（默认播放离线成片 boot.mp4；经典/兜底走原版实时自绘） ----------
    private void StartBootStage()
    {
        if (_useVideo) { StartBootVideoStage(direct: _palm is null); return; }
        StartLiveBootStage();
    }

    private void StartLiveBootStage()
    {
        MarkIntroStarted();
        _boot = new BootWindow();
        _boot.Finished += OnBootFinished;
        _boot.Show();
        // 开场阶段不预构建完整主界面：内存峰值显著降低，也不与动画争抢 UI 线程
        _boot.StartAnimation();
    }

    private void OnBootFinished()
    {
        if (_transitioning) return;
        ClosePalm(); // 正常流程掌纹窗已在淡入完成时关闭；此处兜底（如淡入期间跳过开机页）
        var bt = _boot;
        bool skipped = bt?.WasSkipped == true;
        if (bt is not null) bt.Finished -= OnBootFinished;

        if (skipped)
        {
            BeginRevealMain(bt);
            return;
        }

#if VARIANT_PALM_BOOT
        // 掌纹+开机动画版（代码版）：实时开机动画结束后直接进入主界面
        if (bt is not null) { BeginRevealMain(bt); return; }
#endif
        // 新方案：原版开机页自然结束后，渐入赛博故障风暴 Logo 视频（原版开机页保持在底层直至淡入完成）
        if (_useVideo)
        {
            StartLogoVideoStage(direct: false);
            return;
        }

        // 经典/兜底：Boot 保持不透明在底层，Splash 以 0→1 交叉淡入（0.62s）覆盖并同步启动时间轴
        var splash = new SplashWindow();
        _splash = splash;
        splash.Finished += OnSplashFinished;
        splash.Opacity = 0;
        splash.Show();
        splash.StartAnimation();

        var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(620))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        };
        fadeIn.Completed += (_, _) =>
        {
            try { bt?.Close(); } catch { /* ignore */ }
            _boot = null;
            // 淡入完成后清除 Opacity 动画并恢复完全不透明：释放分层窗口整屏缓冲，降低 Logo 动画期间内存/CPU
            try
            {
                splash.BeginAnimation(UIElement.OpacityProperty, null);
                splash.Opacity = 1;
            }
            catch { /* ignore */ }
            // 不做阻塞式 GC/Trim，避免 Logo 动画起点卡顿；回收推迟到主界面转场后的后台清理
        };
        splash.BeginAnimation(UIElement.OpacityProperty, fadeIn);
    }

    // ---------- 第二段：霓虹代码 Logo 动画（3.45s） ----------
    private void StartSplashStage()
    {
        MarkIntroStarted();
        var splash = new SplashWindow();
        _splash = splash;
        splash.Finished += OnSplashFinished;
        splash.Show();
        splash.StartAnimation();
    }

    private void OnSplashFinished()
    {
        if (_transitioning) return;
        var sp = _splash;
        if (sp is not null) sp.Finished -= OnSplashFinished;
        BeginRevealMain(sp);
    }

    /// <summary>开场结束：此时才构建主界面（减少启动峰值与卡顿），再交叉淡入主界面。</summary>
    private void BeginRevealMain(Window? cover)
    {
        if (_transitioning) return;
        _transitioning = true;
        try
        {
            EnsureMain();
            var main = _main!;
            var root = main.RootGrid;

            root.Opacity = 0;
            var scale = new ScaleTransform(1.035, 1.035);
            root.RenderTransformOrigin = new Point(0.5, 0.5);
            root.RenderTransform = scale;

            var dur = TimeSpan.FromMilliseconds(430);
            var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            root.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.035, 1.0, dur) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.035, 1.0, dur) { EasingFunction = ease });

            main.Show();
            _mainShown = true;

            // 转场收尾：清除变换/动画，并做非阻塞 GC + 工作集收缩（不暂停 UI 线程）
            var cleanup = new DispatcherTimer(DispatcherPriority.Background) { Interval = dur + TimeSpan.FromMilliseconds(180) };
            cleanup.Tick += (_, _) =>
            {
                cleanup.Stop();
                root.BeginAnimation(UIElement.OpacityProperty, null);
                root.Opacity = 1;
                root.RenderTransform = Transform.Identity;
                // 主界面已稳定显示约 0.6 s 才清除崩溃标记并回收开场内存：若转场期间原生异常退出，下次启动仍能自动安全模式恢复
                if (_boot is null && _bootV is null && _splash is null && _video is null && _palm is null)
                {
                    ClearIntroMarker();
                    ShutdownMode = ShutdownMode.OnMainWindowClose;
                    JiaohaoOS.MainWindow.ReleaseSplashMemoryNonBlocking();
                }
            };
            cleanup.Start();

            if (cover is not null)
            {
                var extraCover = _boot is not null && !ReferenceEquals(_boot, cover) ? _boot : null;
                double current = cover.Opacity;
                if (double.IsNaN(current) || current < 0.03) current = 0.03;
                if (current > 1.0) current = 1.0;
                cover.BeginAnimation(UIElement.OpacityProperty, null);
                cover.Opacity = current;

                var fade = new DoubleAnimation(current, 0, TimeSpan.FromMilliseconds(390))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
                };
                fade.Completed += (_, _) =>
                {
                    // 主界面已完全淡入且可见后再关闭遮罩窗（含静音视频窗口）；崩溃标记延后到 cleanup 稳定计时器清除
                    try { cover.Close(); } catch { /* ignore */ }
                    try { extraCover?.Close(); } catch { /* ignore */ }
                    CloseBootVideo();
                    ClosePalm();
                    _splash = null;
                    _boot = null;
                    _video = null;
                    // cleanup 定时器 (dur+180ms = 610ms) 负责 ClearIntroMarker / 切换 ShutdownMode / 回收内存
                };
                cover.BeginAnimation(UIElement.OpacityProperty, fade);
            }
            else
            {
                CloseBootVideo();
                ClosePalm();
                _splash = null;
                _boot = null;
                _video = null;
                // 不立即清除崩溃标记；由 cleanup 定时器在主界面稳定约 0.6 s 后统一处理
            }
        }
        catch (Exception ex)
        {
            LogError(ex);
            TryRecoverFromIntroFailure();
        }
        finally
        {
            if (_mainShown) _transitioning = false;
        }
    }

    /// <summary>开场阶段异常兜底：关闭所有开场窗口并直接显示主界面，避免进程异常退出。</summary>
    private bool TryRecoverFromIntroFailure()
    {
        if (_mainShown) return false;
        try
        {
            _transitioning = false;
            ClosePalm();
            try { _palmLive?.Close(); } catch { /* ignore */ }
            _palmLive = null;
            CloseBootVideo();
            try { _boot?.Close(); } catch { /* ignore */ }
            try { _splash?.Close(); } catch { /* ignore */ }
            try { _video?.Close(); } catch { /* ignore */ }
            _boot = null;
            _splash = null;
            _video = null;
            EnsureMain();
            if (!_main!.IsVisible)
            {
                _main.RootGrid.Opacity = 1;
                _main.RootGrid.RenderTransform = Transform.Identity;
                _main.Show();
            }
            _mainShown = true;
            ClearIntroMarker();
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            LogError(new InvalidOperationException("开场动画异常：已自动跳过开场并恢复进入主界面"));
            return true;
        }
        catch
        {
            return false;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        BootVideoService.Cleanup();
        IntroVideoService.Cleanup();
        PalmVideoService.Cleanup();
        MvpVideoService.Cleanup();
        MusicService.Shutdown();
        base.OnExit(e);
    }

    private static void LogError(Exception ex)
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "app-error.log");
            File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n");
        }
        catch { /* ignore */ }
    }

    private static System.Threading.Mutex? _singleInstance;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }
}
