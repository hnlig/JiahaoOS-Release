# JiahaoOS 2.1.1 · palm-logo-code · 掌纹解锁 + Logo 界面 · 代码版
# Palm Unlock + Cyber Storm Logo — Code Edition

> **版本号 / Version**: `2.1.1` ｜ **Tag**: `v2.1.1-palm-logo-code` ｜ **构建属性 / Variant**: `-p:Variant=PalmLogoCode` ｜ **平台**: Windows 10/11 x64 ｜ **许可**: MIT
> **配置较低电脑强烈推荐使用视频版 / Low-spec PCs: Video Edition is strongly recommended**（本类型视频版：2.1.0 palm-logo-video）。视频版直接解码离线成片，对 CPU/核显要求低、播放更稳定；代码版为实时渲染，更适合中高配置机器或需要小体积/无视频解码的场景。**

---

## 一、功能介绍 / Features

### 1.1 本版本定位
- **类型**：掌纹解锁 + Logo 界面 · 代码版
- **开场范围与流程**：掌纹解锁（WPF 实时 PalmLiveCanvas 复用 PalmRenderer）→ Logo（实时 CyberStormRenderer）→ 主界面（不含开机）
- **开场实现方式**：掌纹与 Logo 均由 WPF 代码实时绘制且复用成片同源渲染器：PalmRenderer（LiveIntro/PalmRenderer.cs）+ CyberStormRenderer（LiveIntro/Renderer.cs，视频对应时间轴 2.9s–8.0s 共 5.10s）；不打包 palm.mp4 / intro.mp4 / palm_idle.png
- **打包开场资源**：无开场视频；共享资源 + LiveIntro/PalmRenderer.cs、LiveIntro/Renderer.cs、Controls/PalmLiveCanvas.cs、Controls/SplashCanvas.cs

### 1.2 启动流程（逐步）
- 1. 启动显示掌纹锁定待机帧（WPF 实时绘制）。
- 2. 按下/触摸任意区域由 PalmLiveCanvas 实时绘制掌纹识别与验证（5.00s 时间轴）。
- 3. 验证通过后进入实时赛博故障风暴 Logo（CyberStormRenderer 按 intro.mp4 对应 2.9s–8.0s 时间轴实时绘制 5.10s，不可跳过）。
- 4. Logo 结束渐入主界面（不播放开机动画）。

### 1.3 内部核心功能（所有版本均完整包含）
1. **磁盘扫描（F1）**
   - 真实磁盘遍历统计：文件数、目录数、累计占用、当前扫描速率、耗时；支持选择盘符（本地固定盘）、取消扫描、查看运行日志。
   - **CMD 弹窗与回车确认**：点击「▶ 开始扫描 (F5)」先弹出 CMD 窗口（标题 `JIAOHAO OS DISK SCAN :: X: [WAIT ENTER]`，不校验输入内容，任意输入后按回车即启动扫描），同一 CMD 窗口随后切换 `[LIVE TRAVERSAL]` 执行 `dir /s /a-d /-c` 目录遍历；扫描结束默认 3 秒自动关闭，可在左侧设置保持打开。
   - 数据可视化：空间构成环图、文件类型 Top6 分布条、实时扫描速率面积图、大文件 Top20 列表、扫描日志（最近 40 条）。
2. **扫盘页右侧性能实时监控**
   - 固定显示 CPU 使用率、内存占用（% + 已用/总量）、磁盘读写（读/写 MB/s）、网络流量（↓/↑ KB/s）四项实时数值 + 60 点平滑面积曲线，1Hz 后台采样，不阻塞扫描与界面。
3. **股票行情（F2）**
   - 本地模拟纳斯达克指数与 8 只自选股（苹果 AAPL、英伟达 NVDA、亚马逊 AMZN、微软 MSFT、谷歌 GOOGL、特斯拉 TSLA、Meta、AMD），每 1.5s 随机游走刷新（可关自动刷新/手动刷新），完全离线。
   - 指数与个股日 K 线：36 交易日、MA5/MA10、成交量柱、悬停/触摸十字线、开盘/最高/最低/收盘读数。
   - **股票登录与灵动岛**：进入行情自动弹出「股票账户登录」（不校验账户名与密码，任意输入或留空均可，回车/点击登录）；登录成功顶部灵动岛显示「xxx 账户登录成功」约 3.6s，页头显示「● 已登录：xxx」，可切换账户。
4. **硬件信息（F3）**：CPU 型号/核心、内存、显卡、主板/系统、磁盘容量等静态信息 + 每秒刷新 CPU 频率/占用、内存、GPU、网络、电池、磁盘与运行时长实时监控。
5. **性能监控（F4）**：CPU/内存/网络 1Hz 历史曲线与指标仪表盘。
6. **快捷工具（F6）**：白名单启动本地程序（计算器、记事本、CMD、任务管理器等，可自定义路径）。
7. **音乐合成器（右下角悬浮面板）**：双曲目《嘉豪の小曲完整版》/《Faded - Alan Walker》（内嵌 MP3）；水平线性进度条（拖动跳转）、播放/暂停、单曲循环、静音、音量、LOW/MID/HI 均衡条、22 柱频谱 + 示波器；调节 Windows 系统主音量并双向同步。启动即连续播放，不切歌。
8. **MVP 结算**：合成器上方「✦ MVP 结算 ✦」按钮，模态全屏播放内嵌 `mvp.mp4`《梦的翅膀》（1280×720、22.85s、含音轨；播放时自动暂停背景音乐，关闭恢复），支持进度拖动/播放暂停/重播/±5s/Esc。
9. **装逼模式（默认常开）**：霓虹粉主题、增强粒子与代码雨、动画时长放大与音效；可在顶部切换。
10. **规格说明与关于**：顶部「规格说明」浮层展示完整设计文档、快捷键与版本信息。

---

## 二、安装与使用说明 / Installation & Usage

### 2.1 运行环境
- Windows 10 / 11 x64（推荐 1920×1080 及以上分辨率，全屏无边框运行）。
- 自包含单文件 exe，内置 .NET 10 运行时与全部资源，无需安装 .NET / 解压资源；约 158,417,746 字节（151.1 MB）。
- 不依赖网络；首次启动仅在本机临时目录解压音频/视频缓存（`%TEMP%\JiaohaoOS\`）。

### 2.2 安装与启动
1. 从本 Release 下载 `JiahaoOS-2.1.1-palm-logo-code-win-x64.exe`，放置到任意目录（建议非系统盘、路径不含特殊字符）。
2. 双击运行；Windows 可能提示未知发布者，选择「更多信息 → 仍要运行」。
3. 首次启动按本版本「启动流程」播放开场（本版本开场过程**不可点击/按键跳过**，确保完整呈现）。
4. 进入主界面后为全屏无边框；按 `Esc` 退出全屏为可调整窗口，`F11` 或双击标题栏可重新全屏。

### 2.3 快捷键
| 快捷键 | 功能 |
|---|---|
| `F1` / `F2` / `F3` / `F4` / `F6` | 切换 磁盘扫描 / 股票行情 / 硬件信息 / 性能监控 / 快捷工具 |
| `F5` | 开始扫描（先弹出 CMD 回车确认窗口） |
| `Ctrl + M` | 播放 / 暂停背景音乐 |
| `Esc` | 关闭规格浮层 / 退出全屏（全屏时） |
| `F11` | 切换全屏 / 窗口模式 |
| `Alt + F4` | 退出程序 |

### 2.4 常用启动参数
| 参数 | 说明 |
|---|---|
| `--no-bgm` | 不自动播放背景音乐 |
| `--no-splash` | 跳过全部开场直入主界面 |
| `--safe-mode` | 安全模式（跳过开场 + 软件渲染，排障用） |
| `--classic-intro` / `--no-video` | 使用实时 WPF 开场（仅完整版/混合流程支持） |
| `--low-spec` | 强制低配帧率/粒子自适应 |
| `--normal` | 关闭装逼模式（标准青霓主题） |

### 2.5 常见问题 / FAQ
- **开场卡住或异常？** 查看 exe 同目录 `app-error.log`；成片解码失败/超时会自动回退实时渲染，不影响进入主界面。
- **展开开场/音乐没声音？** 检查系统音量与合成器 `SYSTEM VOLUME`/静音；`--no-bgm` 会禁用自动音乐。
- **扫盘 CMD 窗口闪退？** 确认系统 `cmd.exe` 可用；可在左侧关闭「扫盘时弹出 CMD 过程窗口」或缩短延迟。
- **股票登录校验失败？** 本软件登录为演示流程，任意内容或留空均可，直接按回车。
- **如何彻底清理？** 删除 exe；删除 `%TEMP%\JiaohaoOS\` 缓存与 `%LOCALAPPDATA%\JiaohaoOS\` 标记/配置。

---

## 三、版本差异说明 / Version Differences

### 3.1 本版本详细差异
相比 2.1.0 palm-logo-video：画面与视频版逐帧一致（同一份渲染代码与时间轴），但实时绘制、不加载视频、exe 小约 19.6 MB、无解码峰值；代价是更依赖 CPU/GPU，低配置电脑建议使用视频版 2.1.0。相比 2.0.1 palm-boot-code：跳过开机动画，直接以实时赛博故障风暴 Logo 收尾。

### 3.2 同类型：视频版 vs 代码版
| 对比项 | 视频版（Video） | 代码版（Code） |
|---|---|---|
| 开场实现 | 播放离线录制 MP4 成片（palm/boot/intro.mp4） | WPF 实时绘制（复用同源渲染器：PalmRenderer / CyberStormRenderer / BootCanvas） |
| 画面一致度 | 基准成片 | 与成片逐帧一致（同一套渲染代码与时间轴） |
| 开场资源 | 打包对应 MP4 + 待机图 | 不打包任何开场 MP4/待机图 |
| 硬件要求 | **低**（只需 H.264 解码；老旧核显/低配电脑推荐） | 较高（实时绘制，依赖 CPU/GPU，中高配更流畅） |
| exe 体积 | 较大（含视频资源） | 较小（无开场视频） |
| 流畅度 | 播放稳定、不易掉帧；推荐低配置电脑优先选用 | 无视频解码；高配机可 30fps 流畅实时渲染 |
| 跳过规则 | 完整播放不可跳过 | 完整播放不可跳过 |

### 3.3 不同类型版本对比
| 版本 | 版本号 | 开场范围 | 开场实现 | exe 体积 |
|---|---|---|---|---|
| core-video | 1.0.0 | 无开场 | 成品交付（无视频） | 158,417,746 B |
| core-code | 1.0.1 | 无开场 | 源码工程交付（无视频） | 158,417,746 B |
| palm-boot-video | 2.0.0 | 掌纹解锁 + 开机动画 | 视频播放（推荐低配） | 167,973,714 B |
| palm-boot-code | 2.0.1 | 掌纹解锁 + 开机动画 | 实时渲染（画面同视频） | 158,417,746 B |
| palm-logo-video | 2.1.0 | 掌纹解锁 + Logo 界面 | 视频播放（推荐低配） | 178,062,162 B |
| palm-logo-code | 2.1.1 | 掌纹解锁 + Logo 界面 | 实时渲染（画面同视频） | 158,417,746 B |
| full-video | 3.0.0 | 掌纹 + 开机 + Logo 完整开场 | 视频播放（完整归档） | 178,991,954 B |

### 3.4 性能与兼容建议
- **低配置电脑 / 老旧核显 / 8GB 内存设备：强烈推荐视频版（core-video 1.0.0 / palm-boot-video 2.0.0 / palm-logo-video 2.1.0 / full-video 3.0.0）**，对配置要求最低、播放最稳。
- 视频版成片均在进入前已预热/流式解码，内存峰值较低（整链实测约 210–260 MB，主界面稳定约 100–150 MB）；代码版实时渲染更吃 CPU/GPU，但资源小、无需视频解码。
- 低配参数 `--low-spec` 自动降帧与粒子减半；开场动画与音乐不依赖网络。

---

## 四、文件清单与校验 / Files & Verification
| 文件 | 大小 | SHA-256 |
|---|---|---|
| `JiahaoOS-2.1.1-palm-logo-code-win-x64.exe` | 158,417,746 字节 | `f6688140294109c9b44f33da763d80f6a6b84bb6fdb96bb77421732c45420417` |
| `SHA256SUMS.txt` | 校验文件 | 内容与上表一致 |
| 源码 | GitHub 自动生成的 Source code zip / 仓库 `main` 分支 | — |

- 运行期缓存：`%TEMP%\JiaohaoOS\`（音频/开场视频缓存，可安全删除）；`%LOCALAPPDATA%\JiaohaoOS\`（运行标记/设置）。
- 第三方素材：`bgm.mp3`（嘉豪の小曲完整版）、`faded.mp3`（Faded - Alan Walker）、`mvp.mp4`（梦的翅膀）；版权归原作者/权利人，仅用于演示与个人学习，商业使用请替换或获得授权。

---

## 五、源码与构建 / Source & Build
- 仓库：https://github.com/hnlig/JiahaoOS-Release （`variants/palm-logo-code/README.md` 为本版本说明；共享主源码位于仓库根目录，实时渲染器位于 `LiveIntro/`，离线成片渲染工具位于 `tools/IntroVideo/`，移动端 PWA 归档位于 `mobile/`）。
- 构建环境：Windows 10/11 x64 + .NET 10 SDK。
- 本版本构建命令：
```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false `
  -p:DebugType=none -p:Variant=PalmLogoCode -p:Version=2.1.1 -o publish
```
- 全部版本：`powershell -ExecutionPolicy Bypass -File tools\build-variants.ps1`。

## 六、许可 / License
MIT License（见仓库 `LICENSE`）；素材版权归原作者所有，详见 `LICENSE` 与上方素材声明。
