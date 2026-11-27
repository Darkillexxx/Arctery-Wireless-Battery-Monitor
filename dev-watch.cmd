@echo off
rem Developer helper: rebuild and reinstall Arctery in the background whenever deploy.request appears here.
rem Runs hidden until dev-watch.stop appears in this folder (or you sign out).
start "" powershell -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "%~dp0tools\dev-watch.ps1"
echo Arctery dev watcher started in the background.
timeout /t 3 >nul
