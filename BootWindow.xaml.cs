using System.Windows;
using System.Windows.Input;

namespace JiaohaoOS;

/// <summary>手机开机风格启动界面窗口：全屏纯黑置顶，承载 BootCanvas；完整播放 2.45s，不接受点击/按键跳过。</summary>
public partial class BootWindow : Window
{
    public event Action? Finished;

    public bool WasSkipped => Stage.Skipped;

    public BootWindow()
    {
        InitializeComponent();
        Stage.Finished += () => Finished?.Invoke();
    }

    /// <summary>宿主完成主界面预构建后调用，启动 2.45s 手机启动页时间轴。</summary>
    public void StartAnimation() => Stage.Begin();
}
