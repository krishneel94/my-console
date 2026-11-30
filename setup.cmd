@echo off
rem Double-click to set up (or update) this PC as a living-room console. Arguments are passed on, e.g. setup.cmd -Configure
net session >nul 2>&1 || (powershell -NoProfile -Command "Start-Process -Verb RunAs -FilePath '%~f0' -ArgumentList '%*'" & exit /b)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0setup.ps1" %*
pause
