# Jiahao OS · 多版本发布仓库 / Multi-Variant Release Repository

面向 Windows 的「嘉豪风格」全屏炫技终端（原生 C# WPF，零第三方库，自包含单文件 exe）。本仓库用**单一源码树 + 构建属性**发布 6 个可独立版本（3 种开场范围 × 视频版/代码版）并归档完整三开场视频版；另含移动端 PWA 横屏版（`mobile/`）与开场离线渲染工具（`tools/IntroVideo/`）。

> **强烈建议：低配置电脑 / 老旧核显 / 8GB 内存设备优先使用「视频版」**（1.0.0 core-video、2.0.0 palm-boot-video、2.1.0 palm-logo-video、3.0.0 full-video）。视频版直接解码离线成片，**配置要求低**、播放稳定；代码版（1.0.1 / 2.0.1 / 2.1.1）为 WPF 实时渲染，与视频版画面一致（复用同源渲染器），但不含开场 MP4、体积更小，更适合中高配机器或需要源码/小体积的场景。

## 版本矩阵 / Version Matrix（版本号采用 1.0.0 / 2.1.0 语义化形式）

| 版本号 | Release / Tag | 类型 | 启动流程 | 开场实现 | exe 体积 | 建议 |
|---|---|---|---|---|---|---|
| 1.0.0 | v1.0.0-core-video | Core 仅内部程序 · 视频版 | 直入主界面（无开场） | 成品交付（无视频） | 158,417,746 B | 低配推荐（无开场） |
| 1.0.1 | v1.0.1-core-code | Core 仅内部程序 · 代码版 | 直入主界面（无开场） | 源码工程交付（无视频） | 158,417,746 B | 需源码/自行构建 |
| 2.0.0 | v2.0.0-palm-boot-video | PalmBoot 掌纹+开机 · 视频版 | 掌纹 → 开机 → 主界面 | palm.mp4 + boot.mp4（低配推荐） | 167,973,714 B | **低配强烈推荐** |
| 2.0.1 | v2.0.1-palm-boot-code | PalmBoot 掌纹+开机 · 代码版 | 掌纹 → 开机 → 主界面 | 实时 PalmRenderer + BootCanvas（画面同视频） | 158,417,746 B | 中高配/小体积 |
| 2.1.0 | v2.1.0-palm-logo-video | PalmLogo 掌纹+Logo · 视频版 | 掌纹 → Logo → 主界面 | palm.mp4 + intro.mp4（低配推荐） | 178,062,162 B | **低配强烈推荐** |
| 2.1.1 | v2.1.1-palm-logo-code | PalmLogo 掌纹+Logo · 代码版 | 掌纹 → Logo → 主界面 | 实时 PalmRenderer + CyberStormRenderer（画面同视频） | 158,417,746 B | 中高配/小体积 |
| 3.0.0 | v3.0.0-full-video | Full 完整三开场归档 · 视频版 | 掌纹 → 开机 → Logo → 主界面 | palm/boot/intro.mp4（低配推荐） | 178,991,954 B | 完整归档，低配推荐 |

- **每个版本均有独立版本号与详细说明**（功能介绍、安装与使用、版本差异、性能建议、文件清单与 SHA-256、源码构建、许可素材声明）：见 `variants/<版本名>/README.md` 与对应 Release 页面。
- 视频版：播放离线 MP4 成片（palm/boot/intro），**低配置电脑首选**，对 CPU/显卡要求最低。
- 代码版：WPF 实时渲染，复用 `LiveIntro/PalmRenderer.cs`、`LiveIntro/Renderer.cs`、`BootCanvas`（与视频版成片同源，画面逐帧一致）；不打包开场 MP4；实时绘制更依赖 CPU/GPU，低配请改用对应视频版。

## 目录结构 / Directory Layout
```
JiahaoOS-Release/
├─ README.md、LICENSE、CHANGELOG.md
├─ JiaohaoOS.csproj、App.xaml(.cs)、MainWindow.xaml(.cs)
├─ Controls/（BootCanvas、SplashCanvas、PalmLiveCanvas、图表、代码雨、频谱）
├─ LiveIntro/（PalmRenderer.cs、Renderer.cs：代码版实时复用与成片同源渲染器）
├─ PalmLiveWindow / Boot* / Intro* / SplashWindow / MvpVideoWindow 等
├─ assets/（共享与开场视频/音乐/图标，按 -p:Variant 条件打包）
├─ variants/<core-video|core-code|palm-boot-video|palm-boot-code|palm-logo-video|palm-logo-code|full-video>/README.md
├─ docs/（BUILD.md、VERSION_MATRIX.md、DESKTOP_FULL_README.md）
├─ tools/IntroVideo/ 与 tools/build-variants.ps1
├─ mobile/（PWA 横屏版：README.md、MOBILE_ADAPTATION.md、预览图）
└─ preview/（桌面版截图）
```

## 快速开始 / Quick Start
1. 打开 Releases，按上表下载：**低配置电脑优先下载视频版**；只需内部功能（无开场）选 1.0.0 / 1.0.1；需要源码自行构建可选 code 版。
2. 下载 exe 与 `SHA256SUMS.txt`，校验后双击运行（Windows 10/11 x64，自包含免安装、免联网）。
3. 详细操作（逐版本启动流程、快捷键、启动参数、FAQ、版本差异、构建命令）见 `variants/<版本名>/README.md`。
4. 移动端 PWA 横屏版见 `mobile/README.md`。

## 文档 / Docs
`variants/*/README.md`（各版本详细说明）· `docs/VERSION_MATRIX.md` · `docs/BUILD.md` · `docs/DESKTOP_FULL_README.md` · `mobile/README.md`

## 许可 / License
MIT（`LICENSE`）。`bgm.mp3`、`faded.mp3`、`mvp.mp4` 版权归原作者/权利人所有，仅用于演示与个人学习；商业分发前请替换或获得授权。
