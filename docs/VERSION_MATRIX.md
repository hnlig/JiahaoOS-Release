# 版本矩阵 / Version Matrix

见根 README 的版本矩阵表；六版本命名 `JiahaoOS-v2.1.0-<core|palm-boot|palm-logo>-<video|code>`。

| 版本 | Variant 属性 | 流程 | 开场资源 |
|---|---|---|---|
| core-video | `CoreVideo` | 启动直达主界面（无掌纹解锁 / 开机动画 / Logo 界面） | shared only (logo/app.ico/bgm/faded/mvp) |
| core-code | `CoreCode` | 启动直达主界面（无掌纹解锁 / 开机动画 / Logo 界面） | shared only (logo/app.ico/bgm/faded/mvp) |
| palm-boot-video | `PalmBootVideo` | 掌纹解锁（palm.mp4，按下开始识别→验证通过才解锁）→ 开机动画（boot.mp4）→ 主界面（不含 Logo） | palm.mp4, boot.mp4, palm_idle.png + shared |
| palm-boot-code | `PalmBootCode` | 掌纹解锁（WPF 实时绘制 PalmLiveWindow）→ 开机动画（实时 BootCanvas）→ 主界面（不含 Logo） | 无开场视频（仅 logo/app.ico/bgm/faded/mvp） |
| palm-logo-video | `PalmLogoVideo` | 掌纹解锁（palm.mp4）→ 赛博故障风暴 Logo（intro.mp4 5.10s）→ 主界面（不含开机动画） | palm.mp4, intro.mp4, palm_idle.png + shared |
| palm-logo-code | `PalmLogoCode` | 掌纹解锁（WPF 实时 PalmLiveWindow）→ Logo 动画（实时 SplashCanvas）→ 主界面（不含开机） | 无开场视频（仅 logo/app.ico/bgm/faded/mvp） |

归档：`v2.1.0-full-video`（完整三开场视频，Variant=Full 默认构建）。
