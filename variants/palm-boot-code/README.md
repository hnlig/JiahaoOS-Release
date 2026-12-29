# JiahaoOS-v2.1.0-palm-boot-code · 掌纹解锁 + 开机动画 · 代码版
# Palm Unlock + Boot Animation - Code

- **类型 / Scope**: 掌纹解锁 + 开机动画 · 代码版
- **实现 / Implementation**: 开场由 WPF 代码实时绘制，复用与视频版成片相同的渲染器代码（PalmRenderer/CyberStormRenderer 同源，逐帧画面一致）+ 现有 BootCanvas，不打包 palm/boot 视频
- **启动流程 / Startup Flow**: 掌纹解锁（WPF 实时绘制 PalmLiveWindow）→ 开机动画（实时 BootCanvas）→ 主界面（不含 Logo）
- **版本号 / Version**: v2.1.0
- **构建属性 / Variant**: `-p:Variant=PalmBootCode`
- **许可 / License**: MIT（素材版权归原作者，详见 LICENSE）

## 功能介绍 / Features
- 磁盘扫描（真实文件遍历统计、CMD 弹窗、扫描日志、大文件 Top20、类型分布）
- 扫盘页右侧固定性能实时监控（CPU / 内存 / 磁盘读写 / 网络 1Hz 采样 + 平滑曲线）
- 股票行情：美股本地模拟随机游走、纳指与 8 只自选股、日 K（MA5/MA10/成交量）、股票登录（不校验，任意输入/留空）与顶部灵动岛「xxx 账户登录成功」
- 硬件信息（静态 + 实时监控）与性能仪表盘
- 快捷工具、装逼模式（默认常开）、MVP 结算（本地 mvp.mp4《梦的翅膀》）、双曲目音乐合成器（嘉豪の小曲 / Faded，线性音量/EQ/频谱）
- 规格说明 / 关于浮层、单实例、崩溃自愈与 `--no-bgm / --no-splash / --safe-mode` 等参数

**本版本开场**: 掌纹解锁（WPF 实时绘制 PalmLiveWindow）→ 开机动画（实时 BootCanvas）→ 主界面（不含 Logo）（开场由 WPF 代码实时绘制，复用与视频版成片相同的渲染器代码（PalmRenderer/CyberStormRenderer 同源，逐帧画面一致）+ 现有 BootCanvas，不打包 palm/boot 视频）

## 安装与使用 / Install & Usage
### 安装与使用 / Install & Usage
1. 系统要求：Windows 10/11 x64（自包含 .NET 10 运行时，无需额外安装环境）。
2. 下载本 Release 附件中的 `win-x64.exe`，双击即可运行；首次启动按版本流程显示开场（完整播放，点击/空格/Esc 不跳过开场）。
3. 主界面快捷键：`F1` 磁盘扫描、`F2` 股票行情、`F3` 硬件信息、`F4` 性能监控、`F6` 快捷工具、`F5` 开始扫描、`Ctrl+M` 播放/暂停音乐、`Esc` 退出全屏（规格浮层打开时先关闭浮层）、`F11` 全屏切换。
4. 扫盘：点击「开始扫描」先弹出 CMD 确认窗口（不校验输入，按回车即启动扫描并继续目录遍历）；默认 3 秒后自动关闭，可在左侧开关为保持打开。
5. 股票登录：进入「股票行情」自动弹出「股票账户登录」，输入任意账户名/密码或留空，按回车或点击「登 录」即可成功并在顶部灵动岛显示「xxx 账户登录成功」。
6. 音乐：启动即自动连续播放《嘉豪の小曲完整版》；右下角合成器可切曲/暂停/调整系统音量与 EQ；MVP 结算按钮位于合成器上方。
7. 故障排查：若开场异常，查看程序目录 `app-error.log`；残留 `%LOCALAPPDATA%\JiaohaoOS\intro.lock` 不会跳过开场，仅手动 `--safe-mode` 才会跳过。
### 源码构建 / Build from source
```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false `
  -p:DebugType=none -p:Variant=PalmBootCode -o publish
```
本版本构建属性 `-p:Variant=PalmBootCode`；Linux/macOS 请使用对应 .NET 10 SDK 命令。全部变体可用 `tools/build-variants.ps1` 一次构建。代码版（Code）不打包开场 MP4，但复用与视频版相同的渲染代码（`LiveIntro/Renderer.cs`、`LiveIntro/PalmRenderer.cs`），因此画面与视频版逐帧一致。

## 版本差异说明 / Version Differences
相对 palm-boot-video：掌纹与开机改为实时 WPF 绘制（掌纹复用 PalmRenderer 与视频画面一致、开机复用 BootCanvas），无需视频解码、体积更小；对 CPU/GPU 略有要求；纯代码版不含 palm.mp4/boot.mp4。

| 对比项 | 说明 |
|---|---|
| 开场范围 | 掌纹解锁（WPF 实时绘制 PalmLiveWindow）→ 开机动画（实时 BootCanvas）→ 主界面（不含 Logo） |
| 开场实现 | 开场由 WPF 代码实时绘制，复用与视频版成片相同的渲染器代码（PalmRenderer/CyberStormRenderer 同源，逐帧画面一致）+ 现有 BootCanvas，不打包 palm/boot 视频 |
| 打包开场资源 | 无开场视频（仅 logo/app.ico/bgm/faded/mvp） |
| 与同类型另一版差异 | 相对 palm-boot-video：掌纹与开机改为实时 WPF 绘制（掌纹复用 PalmRenderer 与视频画面一致、开机复用 BootCanvas），无需视频解码、体积更小；对 CPU/GPU 略有要求；纯代码版不含 palm.mp4/boot.mp4。 |
| 与其它类型差异 | Core 无任何开场；PalmBoot 含掌纹+开机（无 Logo）；PalmLogo 含掌纹+Logo（无开机） |
| exe 体积 | 158,417,746 字节 |

## 文件清单 / Assets
- 附件 exe：`JiahaoOS-v2.1.0-palm-boot-code-win-x64.exe`
- 校验：见附件 `SHA256SUMS.txt`；源码见仓库 `main` 分支与 GitHub 自动生成的 Source code 压缩包。
- 第三方素材：`bgm.mp3`（嘉豪の小曲完整版）、`faded.mp3`（Faded - Alan Walker）、`mvp.mp4`（梦的翅膀），版权归原作者所有，仅供演示/个人使用。
