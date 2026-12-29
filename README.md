# Jiahao OS v2.1.0 · 多版本发布仓库 / Multi-Variant Release Repository

Jiahao OS 是一个面向 Windows 的「嘉豪风格」全屏炫技终端（原生 C# WPF，零第三方库，自包含单文件 exe）。本仓库以 **单一源码树 + 构建属性** 的形式提供 6 个可独立发布的版本（3 种开场范围 × 视频版/代码版），并额外归档完整三开场全视频版。仓库同时包含移动端 PWA 横屏版（`mobile/`，实验归档）与开场成片离线渲染工具（`tools/IntroVideo/`）。

## 版本矩阵 / Version Matrix

| Release / Tag | 类型 | 视频/代码 | 启动流程 | 开场实现 | exe 体积 | 打包开场资源 |
|---|---|---|---|---|---|---|
| `v2.1.0-core-video` | Core 仅内部程序 | Video（成品交付） | 直入主界面 | 无开场 | 158,417,746 B | 无 |
| `v2.1.0-core-code` | Core 仅内部程序 | Code（源码交付） | 直入主界面 | 无开场 | 158,417,746 B | 无 |
| `v2.1.0-palm-boot-video` | PalmBoot 掌纹+开机 | Video | 掌纹 → 开机 → 主界面 | palm.mp4 + boot.mp4 | 167,973,714 B | palm.mp4, boot.mp4, palm_idle.png |
| `v2.1.0-palm-boot-code` | PalmBoot 掌纹+开机 | Code | 掌纹 → 开机 → 主界面 | WPF 实时 PalmLiveCanvas（复用 PalmRenderer）+ BootCanvas | 158,417,746 B | 无 |
| `v2.1.0-palm-logo-video` | PalmLogo 掌纹+Logo | Video | 掌纹 → Logo → 主界面 | palm.mp4 + intro.mp4 | 178,062,162 B | palm.mp4, intro.mp4, palm_idle.png |
| `v2.1.0-palm-logo-code` | PalmLogo 掌纹+Logo | Code | 掌纹 → Logo → 主界面 | WPF 实时 PalmLiveCanvas（复用 PalmRenderer）+ CyberStormRenderer | 158,417,746 B | 无 |
| `v2.1.0-full-video` | Full 完整归档 | Video | 掌纹 → 开机 → Logo → 主界面 | palm.mp4 + boot.mp4 + intro.mp4 | 178,991,954 B | 全部开场视频 |

- **Video 版**：开场段落播放离线录制的 MP4 成片（旧电脑解码即可、低负载、体积较大）。
- **Code 版**：开场段落由 WPF 代码实时绘制（体积小、无视频解码；掌纹/Logo 代码版直接复用与成片相同的 `PalmRenderer` / `CyberStormRenderer` 渲染器（`LiveIntro/`），画面与视频版逐帧一致；开机复用 `BootCanvas`）。
- 每个 Tag 对应一个 GitHub Release，附件包含 `JiahaoOS-v2.1.0-<名称>-win-x64.exe` 与 `SHA256SUMS.txt`，并附双语版本说明 `variants/<名称>/README.md`。

## 目录结构 / Repository Layout

```
JiahaoOS-Release/
├─ README.md                         本文件（中英双语总览）
├─ LICENSE                           MIT（素材来源声明）
├─ JiaohaoOS.csproj                  主工程（-p:Variant=... 六变体条件资源/流程）
├─ App.xaml(.cs) / MainWindow.*      应用入口与主界面
├─ Controls/                         BootCanvas、SplashCanvas、PalmLiveCanvas(代码版掌纹)、CodeRain、图表、合成器
├─ Models/ Services/                 扫描/行情/硬件/性能/音乐/MVP 等服务
├─ PalmLiveWindow.xaml(.cs)          代码版掌纹解锁实时窗口（新增）
├─ *VideoWindow.xaml(.cs)            视频版开场窗口（Palm/Boot/Intro/MVP）
├─ BootWindow / SplashWindow         实时开机 / 实时 Logo 窗口（代码版/兜底）
├─ assets/                           共享与开场结构/视频/音乐/图标资源（按变体条件打包）
├─ variants/<六版本>/README.md        各版本双语说明（功能介绍/安装使用/版本差异）
├─ docs/                             架构与全量桌面版说明、构建说明
├─ tools/IntroVideo/                 开场成片离线渲染工具（Palm/Boot/Storm）
├─ tools/build-variants.ps1          一键构建 6 个变体 exe
├─ mobile/                           移动端 PWA 横屏版 + 设计文档 MOBILE_ADAPTATION.md + README.md
├─ preview/                          截图
└─ docs/DESKTOP_FULL_README.md       原始桌面完整版详细文档
```

## 快速开始 / Quick Start
- 普通用户：到 [Releases](../../releases) 按下方建议下载对应 exe 双击运行（Windows 10/11 x64，无需安装运行环境）。
  - 旧电脑/核显希望低负载：选 **Video** 版；希望免视频解码、体积小：选 **Code** 版。
  - 需要扫盘/行情/硬件/性能/工具/音乐/MVP 等内部功能：任意版本均完整包含。
- 源码构建：`dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false -p:DebugType=none -p:Variant=PalmBootVideo -o publish`（六变体属性见 `docs/VERSION_MATRIX.md` / `variants/*/README.md`；全量构建 `tools/build-variants.ps1`）。
- 移动端 PWA 横屏版：`mobile/README.md`（`start-server.bat` 或任意静态服务器；PWA 离线安装需 HTTPS）。

## 版本差异摘要 / Differences
- **Core**：无掌纹/开机/Logo 开场，启动直入主界面；video/code 区分在交付形态（video 为预编译成品导向，code 为源码工程导向，功能同构）。
- **PalmBoot**：掌纹解锁 + 开机动画后直接进主界面（不含 Logo）。
- **PalmLogo**：掌纹解锁 + Logo 界面后直接进主界面（不含开机动画）。
- **Video vs Code**：同一流程下，Video 打包 MP4 并播放；Code 不打包对应 MP4，由 WPF 实时绘制且复用与成片相同的渲染代码（PalmRenderer / CyberStormRenderer / BootCanvas），画面与视频版一致。
- 详细说明见每个 `variants/<名称>/README.md` 与对应 Release 页面。

## 文档 / Documentation
- 各版本说明：`variants/<名称>/README.md`（功能、安装使用、版本差异、构建）
- 构建与变体：`docs/VERSION_MATRIX.md`、`docs/BUILD.md`
- 桌面完整版详细规格：`docs/DESKTOP_FULL_README.md`
- 移动端改造方案与实现：`mobile/MOBILE_ADAPTATION.md`、`mobile/README.md`

## 许可与素材声明 / License & Assets
代码采用 MIT 协议（见 `LICENSE`）。`bgm.mp3`、`faded.mp3`、`mvp.mp4` 版权归原作者/权利人所有，仅用于演示与个人学习；商业分发前请自行替换或取得授权。
