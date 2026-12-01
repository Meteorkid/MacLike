@echo off
chcp 65001 >nul
setlocal
cd /d "%~dp0"
where pwsh >nul 2>nul
if not errorlevel 1 (
  pwsh -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0MacLike.ps1" %*
) else (
  powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0MacLike.ps1" %*
)
set "RC=%ERRORLEVEL%"
if "%RC%"=="1" pause
endlocal
exit /b %RC%
