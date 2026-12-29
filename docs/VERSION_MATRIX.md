# 版本矩阵 / Version Matrix

| 版本号 | Release / Tag | 类型 | 启动流程 | 开场实现 | exe 体积 | 建议 |
|---|---|---|---|---|---|---|
| 1.0.0 | v1.0.0-core-video | Core 仅内部程序 · 视频版 | 直入主界面（无开场） | 成品交付（无视频） | 158,417,746 B | 低配推荐（无开场） |
| 1.0.1 | v1.0.1-core-code | Core 仅内部程序 · 代码版 | 直入主界面（无开场） | 源码工程交付（无视频） | 158,417,746 B | 需源码/自行构建 |
| 2.0.0 | v2.0.0-palm-boot-video | PalmBoot 掌纹+开机 · 视频版 | 掌纹 → 开机 → 主界面 | palm.mp4 + boot.mp4（低配推荐） | 167,973,714 B | **低配强烈推荐** |
| 2.0.1 | v2.0.1-palm-boot-code | PalmBoot 掌纹+开机 · 代码版 | 掌纹 → 开机 → 主界面 | 实时 PalmRenderer + BootCanvas（画面同视频） | 158,417,746 B | 中高配/小体积 |
| 2.1.0 | v2.1.0-palm-logo-video | PalmLogo 掌纹+Logo · 视频版 | 掌纹 → Logo → 主界面 | palm.mp4 + intro.mp4（低配推荐） | 178,062,162 B | **低配强烈推荐** |
| 2.1.1 | v2.1.1-palm-logo-code | PalmLogo 掌纹+Logo · 代码版 | 掌纹 → Logo → 主界面 | 实时 PalmRenderer + CyberStormRenderer（画面同视频） | 158,417,746 B | 中高配/小体积 |
| 3.0.0 | v3.0.0-full-video | Full 完整三开场归档 · 视频版 | 掌纹 → 开机 → Logo → 主界面 | palm/boot/intro.mp4（低配推荐） | 178,991,954 B | 完整归档，低配推荐 |

- **低配置电脑推荐使用视频版**：1.0.0、2.0.0、2.1.0、3.0.0。
- 代码版与视频版画面一致（同源渲染器），不打包开场 MP4，更依赖 CPU/GPU。
