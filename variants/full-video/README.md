# JiahaoOS 3.0.0 · full-video · 完整三开场归档 · 视频版
# Full Intro Archive — Video Edition (Palm + Boot + Logo)

> **版本号 / Version**: `3.0.0` ｜ **Tag**: `v3.0.0-full-video` ｜ **构建属性**: `-p:Variant=Full` ｜ **平台**: Windows 10/11 x64 ｜ **许可**: MIT
> **推荐使用视频版：本版为完整三开场视频归档，对配置要求低，旧电脑/核显可流畅播放。**

## 一、功能介绍
- **定位**：原有完整三开场流程的成品归档，包含「掌纹解锁视频 → 开机动画视频 → Logo 动画视频」三段完整开场；不属于六个裁剪版本之一。
- **启动流程（逐步）**：
  1. 启动显示掌纹锁定待机帧（`assets/palm_idle.png`，同时后台预热 boot/intro 缓存）。
  2. 按下/触摸屏幕任意区域开始掌纹识别：播放 `palm.mp4`（0.95s–5.00s），扫描两轮掌纹→交叉比对→验证通过；识别期间忽略点击/按键。
  3. 验证通过定格约 0.52s 后自动解锁，0.62s 交叉淡入开机动画 `boot.mp4`（2.467s，不可跳过）。
  4. 开机结束 0.62s 交叉淡入 Logo 动画 `intro.mp4`（5.10s 赛博故障风暴，不可跳过）。
  5. Logo 结束经黑色遮罩 0.43s 渐入主界面；全程背景音乐连续播放。
- **开场资源**：`palm_idle.png`（2,514,570 B）、`palm.mp4`（6,020,299 B）、`boot.mp4`（1,017,987 B）、`intro.mp4`（11,106,537 B）。
- **内部核心功能（全部包含）**：
  1. **磁盘扫描（F1）**：真实遍历统计（文件数/目录数/占用/速率/耗时）；**点击开始先弹出 CMD 确认窗口（不校验输入，回车即启动，同窗口切换 `[LIVE TRAVERSAL]` 执行 `dir /s /a-d /-c`）**；空间构成环图、类型 Top6、实时速率曲线、大文件 Top20、扫描日志、CMD 延迟关闭设置。
  2. **扫盘页右侧性能实时监控**：CPU / 内存 / 磁盘读写 / 网络 四项 1Hz 采样 + 60 点平滑面积曲线。
  3. **股票行情（F2）**：本地模拟纳斯达克指数与 8 只美股自选股，1.5s 随机游走刷新（可关/手动刷新），指数与个股 36 日 K 线（MA5/MA10/成交量/十字线）；进入行情自动弹出「股票账户登录」（不校验账户名密码，任意输入或留空均可，回车/点击登录），成功顶部**灵动岛**显示「xxx 账户登录成功」，页头显示「● 已登录：xxx」。
  4. **硬件信息（F3）**、**性能监控（F4）**、**快捷工具（F6）**、**装逼模式（默认常开）**、**规格说明**。
  5. **音乐合成器**：双曲目《嘉豪の小曲完整版》/《Faded - Alan Walker》；线性进度条/EQ/系统音量/静音/单曲循环、22 柱频谱 + 示波；启动即连续播放不切歌。
  6. **MVP 结算**：合成器上方按钮全屏播放 `mvp.mp4`《梦的翅膀》（1280×720、22.85s、含音轨），自动暂停背景音乐、关闭恢复。
- 完整交互与设计规格见仓库 `docs/DESKTOP_FULL_README.md` 与应用内「规格说明」浮层。

## 二、安装与使用说明
- **系统要求**：Windows 10/11 x64；自包含单文件 exe（178,991,954 字节 / 170.7 MB），无需安装 .NET/解压，无需网络。
- **启动**：双击 `JiahaoOS-3.0.0-full-video-win-x64.exe`；开场完整播放，不可点击/按键跳过；进入主界面默认全屏。
- **快捷键**：`F1` 扫描、`F2` 行情、`F3` 硬件、`F4` 性能、`F6` 工具、`F5` 开始扫描（先弹 CMD 回车确认）、`Ctrl+M` 播放/暂停音乐、`Esc` 关闭浮层/退出全屏、`F11` 全屏切换、`Alt+F4` 退出。
- **启动参数**：`--no-bgm` 不自动播放音乐；`--no-splash` 跳过全部开场直入主界面；`--safe-mode` 安全模式；`--classic-intro` / `--no-video` 使用实时开场回退；`--low-spec` 强制低配帧率自适应；`--normal` 关闭装逼模式。
- **常见问题**：开场异常查看 exe 同目录 `app-error.log`；成片解码失败自动回退实时渲染；媒体缓存 `%TEMP%\JiaohaoOS\` 可删除；`%LOCALAPPDATA%\JiaohaoOS\intro.lock` 不影响正常开场（仅手动 `--safe-mode` 跳过）。

## 三、版本差异说明
| 对比 | 说明 |
|---|---|
| 与 Core（1.0.0 / 1.0.1） | 完整版含掌纹/开机/Logo 三段视频开场；Core 无任何开场直接进主界面 |
| 与 PalmBoot（2.0.0 / 2.0.1） | 完整版比 PalmBoot 多出 5.10s 赛博故障风暴 Logo 动画 |
| 与 PalmLogo（2.1.0 / 2.1.1） | 完整版比 PalmLogo 多出 2.467s 开机动画 |
| 与代码版 | 视频版直接解码离线成片，**配置要求低、旧机更稳（推荐）**；代码版实时渲染同画面，体积小但更吃 CPU/GPU |

## 四、文件清单与校验
| 文件 | 大小 | SHA-256 |
|---|---|---|
| `JiahaoOS-3.0.0-full-video-win-x64.exe` | 178,991,954 字节 | `15555e4ca646b3af3beec38bd80c11785a2b92c049817dc07ed9bc95bf9accc0` |
| `SHA256SUMS.txt` | 校验文件 | 同上 |

## 五、源码与构建
仓库 https://github.com/hnlig/JiahaoOS-Release （`main`）。构建：`dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false -p:DebugType=none -p:Variant=Full -p:Version=3.0.0 -o publish`。

## 六、许可与素材声明
MIT（见 `LICENSE`）。`bgm.mp3`、`faded.mp3`、`mvp.mp4` 版权归原作者/权利人，仅供演示与个人学习。
