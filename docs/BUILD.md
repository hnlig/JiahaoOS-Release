# 构建说明 / Build Guide

环境：Windows 10/11 x64，.NET 10 SDK，无需额外依赖。

## 单版本构建 / Build one variant
```powershell
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=false -p:DebugType=none `
  -p:Variant=PalmBootVideo -o publish
```
`Variant` 取值：`CoreVideo` / `CoreCode` / `PalmBootVideo` / `PalmBootCode` / `PalmLogoVideo` / `PalmLogoCode`；不传时为 `Full` 完整三开场版。资源按 `Variant` 条件嵌入（见 `JiaohaoOS.csproj`），App 启动流程由 `VARIANT_CORE / VARIANT_PALM_BOOT / VARIANT_PALM_LOGO / INTRO_VIDEO / INTRO_CODE` 条件编译控制。

## 全量六版本 / Build all variants
```powershell
powershell -ExecutionPolicy Bypass -File tools\build-variants.ps1
```
输出到 `release-artifacts/`（已加入 .gitignore，不入库；exe 走 GitHub Releases 附件）。

## 开场视频重渲染（可选）
`tools/IntroVideo/` 为离线逐帧渲染工具；桌面版 `--render-boot` 模式可重渲染开机成片，掌纹成片见 `PalmRenderer.cs`。成片导出需 ffmpeg。
