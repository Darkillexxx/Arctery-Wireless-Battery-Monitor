@echo off
rem Builds Arctery, installs it for the current user and starts it.
rem "install.cmd quiet" (used by the developer watcher): no pauses, and Arctery starts without opening its window.
setlocal
set "QUIET="
if /i "%~1"=="quiet" set "QUIET=1"
title Arctery Setup
cd /d "%~dp0"

set "APP=%LOCALAPPDATA%\Programs\Arctery"
set "SHORTCUT=%APPDATA%\Microsoft\Windows\Start Menu\Programs\Arctery.lnk"

echo.
echo   Arctery Setup
echo   -------------
echo.

rem build first: if that fails, the running copy keeps running
rem (full path: with NoDefaultCurrentDirectoryInExePath set, cmd does not look in the current folder)
call "%~dp0build.cmd"
if errorlevel 1 (
  echo.
  if not defined QUIET pause
  exit /b 1
)

echo Closing running copy...
rem ask the app to close itself, so it saves settings and battery history
call :quit

echo Installing to %APP%...
if not exist "%APP%" mkdir "%APP%"
copy /y bin\Arctery.exe "%APP%\Arctery.exe" >nul || goto :copyfail
copy /y bin\Arctery.exe.config "%APP%\Arctery.exe.config" >nul || goto :copyfail

echo Creating Start menu shortcut...
rem paths go through environment variables: a user name with an apostrophe must not break the command
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$s=(New-Object -ComObject WScript.Shell).CreateShortcut($env:SHORTCUT); $s.TargetPath=Join-Path $env:APP 'Arctery.exe'; $s.WorkingDirectory=$env:APP; $s.IconLocation=(Join-Path $env:APP 'Arctery.exe')+',0'; $s.Description='Battery levels of wireless devices on the taskbar'; $s.Save()" >nul 2>&1
if not exist "%SHORTCUT%" echo [warning] The Start menu shortcut could not be created - Arctery itself is installed.

echo Starting Arctery...
rem Start-Process opens it through the shell, so it does not inherit this window's output handles:
rem when the output goes to a pipe (the developer watcher), the caller would otherwise wait until Arctery exits
set "ARGS="
if defined QUIET set "ARGS=--autostart"
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$p=@{FilePath=(Join-Path $env:APP 'Arctery.exe'); WorkingDirectory=$env:APP}; if ($env:ARGS) { $p.ArgumentList=$env:ARGS }; Start-Process @p" >nul 2>&1
if errorlevel 1 start "" "%APP%\Arctery.exe" %ARGS%

echo.
echo [ok] Installed. The battery bar appears on the taskbar in a few seconds.
echo      Click it for a quick overview, double-click it for settings.
echo      Arctery is also in the Start menu and starts with Windows.
echo.
if not defined QUIET timeout /t 6 >nul
exit /b 0

:quit
tasklist /fi "imagename eq Arctery.exe" | find /i "Arctery.exe" >nul
if errorlevel 1 exit /b 0
if exist "%APPDATA%\Arctery" type nul > "%APPDATA%\Arctery\quit.request"
for /l %%i in (1,1,8) do (
  tasklist /fi "imagename eq Arctery.exe" | find /i "Arctery.exe" >nul || goto :quitdone
  ping -n 2 127.0.0.1 >nul
)
rem still running after 8 seconds - close it the hard way
taskkill /im Arctery.exe /f >nul 2>&1
:quitdone
del /f /q "%APPDATA%\Arctery\quit.request" >nul 2>&1
exit /b 0

:copyfail
echo [error] Could not copy files to %APP%.
if not defined QUIET pause
exit /b 1
