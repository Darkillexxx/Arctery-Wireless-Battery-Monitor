@echo off
rem Builds bin\Arctery.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo [error] .NET Framework 4 compiler not found.
  echo         Turn on ".NET Framework 4.8 Advanced Services" in "Turn Windows features on or off".
  exit /b 1
)

if not exist bin mkdir bin
echo Building Arctery...
"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /codepage:65001 ^
  /out:bin\Arctery.exe ^
  /win32icon:assets\Arctery.ico ^
  /win32manifest:src\app.manifest ^
  /resource:assets\icons.dat,icons.dat /resource:assets\Arctery.ico,app.ico /resource:assets\logo.png,logo.png /resource:THIRD-PARTY-NOTICES.md,notices.txt ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:Accessibility.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll ^
  /recurse:src\*.cs > bin\build.log 2>&1
if errorlevel 1 (
  echo.
  echo [error] Build failed. Compiler output ^(bin\build.log^):
  echo.
  type bin\build.log
  exit /b 1
)
copy /y src\App.config bin\Arctery.exe.config >nul || (echo [error] Could not copy App.config & exit /b 1)
echo [ok] bin\Arctery.exe
exit /b 0
