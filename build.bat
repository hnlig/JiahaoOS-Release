@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"

echo [1/3] 构建 Jiaohao OS...
dotnet build -c Release
if errorlevel 1 goto :fail

echo [2/3] 发布自包含单文件 exe（含 .NET 运行时、背景音乐、成片视频与 MVP MV，非压缩以降低内存峰值）...
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false -p:DebugType=none -o publish-standalone
if errorlevel 1 goto :fail

echo [3/3] 复制到 D:\JiaohaoOS.exe...
copy /y "publish-standalone\JiaohaoOS.exe" "D:\JiaohaoOS.exe" >nul
if errorlevel 1 goto :fail

echo 完成：D:\JiaohaoOS.exe（独立运行，无需安装 .NET）
exit /b 0

:fail
echo 构建失败，请检查上方输出。
exit /b 1
