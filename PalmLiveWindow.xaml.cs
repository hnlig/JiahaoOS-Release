using System.Windows;
using System.Windows.Input;

namespace JiaohaoOS;

/// <summary>代码版（Code）掌纹解锁窗口：WPF 实时绘制，不依赖任何视频文件；按下/触摸开始识别，验证通过触发 Verified。</summary>
public partial class PalmLiveWindow : Window
{
    public event Action? Verified;

    public PalmLiveWindow()
    {
        InitializeComponent();
        Stage.Verified += () => Verified?.Invoke();
    }

    public void Start() => Stage.Begin();

    private void OnPointerClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        Stage.Trigger();
    }

    private void OnTouch(object sender, TouchEventArgs e)
    {
        e.Handled = true;
        Stage.Trigger();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter or Key.Return)
        {
            Stage.Trigger();
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    private void OnWindowClosed(object? sender, EventArgs e) => Stage.Stop();
}
