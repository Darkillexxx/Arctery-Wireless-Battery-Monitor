@echo off
rem Stops Arctery and removes it for the current user. Settings stay in %APPDATA%\Arctery.
setlocal
title Arctery Uninstall

echo Stopping Arctery...
rem ask the app to close itself (it saves its battery history), then make sure
tasklist /fi "imagename eq Arctery.exe" | find /i "Arctery.exe" >nul
if not errorlevel 1 (
  if exist "%APPDATA%\Arctery" type nul > "%APPDATA%\Arctery\quit.request"
  for /l %%i in (1,1,8) do (
    tasklist /fi "imagename eq Arctery.exe" | find /i "Arctery.exe" >nul || goto :stopped
    ping -n 2 127.0.0.1 >nul
  )
  taskkill /im Arctery.exe /f >nul 2>&1
)
:stopped
del /f /q "%APPDATA%\Arctery\quit.request" >nul 2>&1

reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v Arctery /f >nul 2>&1
del /f /q "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Arctery.lnk" >nul 2>&1
if exist "%LOCALAPPDATA%\Programs\Arctery" rd /s /q "%LOCALAPPDATA%\Programs\Arctery"

echo.
echo [ok] Arctery removed from this PC and from startup.
echo      Settings and history are kept in %APPDATA%\Arctery - delete that folder to remove them too.
echo.
pause
