using System.Windows;

namespace JiaohaoOS;

/// <summary>启动动画窗口：全屏无边框置顶，承载 SplashCanvas；完整播放 3.85s，不接受点击/按键跳过。</summary>
public partial class SplashWindow : Window
{
    public event Action? Finished;

    public bool WasSkipped => Stage.Skipped;

    public SplashWindow()
    {
        InitializeComponent();
        Stage.Finished += () => Finished?.Invoke();
    }

    /// <summary>宿主完成主界面预构建后调用，启动 3.45s 动画时间轴。</summary>
    public void StartAnimation() => Stage.Begin();
}
