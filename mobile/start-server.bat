@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo ================================================
echo  Jiahao OS Mobile (Landscape PWA) local preview
echo  URL: http://localhost:8765/
echo  Press Ctrl+C to stop
echo ================================================
start "" "http://localhost:8765/"
python -m http.server 8765
