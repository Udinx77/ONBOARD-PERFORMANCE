@echo off
rem Jalankan Collector dan Web Dashboard, masing-masing di jendela sendiri.
set "ROOT=%~dp0"
rem Folder source tidak berisi .dll, jadi pakai folder deploy.
if not exist "%ROOT%collector\FmsOnboard.Collector.dll" set "ROOT=C:\FmsOnboard\"

if not exist "%ROOT%collector\FmsOnboard.Collector.dll" goto :missing
if not exist "%ROOT%web\FmsOnboard.Web.dll" goto :missing

start "FMS Collector" cmd /c ""%ROOT%collector\start_collector.bat""
rem Collector disiapkan dulu supaya database sudah ada saat Web membukanya.
ping -n 6 127.0.0.1 >nul
start "FMS Web" cmd /c ""%ROOT%web\start_web.bat""
exit /b 0

:missing
echo Aplikasi belum dipublish ke %ROOT%
echo Jalankan dotnet publish untuk Collector dan Web terlebih dahulu.
pause
exit /b 1
