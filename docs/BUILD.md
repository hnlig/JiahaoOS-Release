# 构建说明 / Build Guide

环境：Windows 10/11 x64 + .NET 10 SDK。

## 单版本构建
```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false `
  -p:DebugType=none -p:Variant=PalmBootVideo -p:Version=2.0.0 -o publish
```
| Variant | Version | 版本名 |
|---|---|---|
| CoreVideo | 1.0.0 | core-video |
| CoreCode | 1.0.1 | core-code |
| PalmBootVideo | 2.0.0 | palm-boot-video |
| PalmBootCode | 2.0.1 | palm-boot-code |
| PalmLogoVideo | 2.1.0 | palm-logo-video |
| PalmLogoCode | 2.1.1 | palm-logo-code |
| Full | 3.0.0 | full-video |

## 全量构建
```powershell
powershell -ExecutionPolicy Bypass -File tools\build-variants.ps1
```
输出到 `release-artifacts/`（已 .gitignore，不入库；exe 作为 Releases 附件）。代码版实时复用 `LiveIntro/PalmRenderer.cs`、`LiveIntro/Renderer.cs`、`Controls/BootCanvas.cs`，与视频成片同源。
