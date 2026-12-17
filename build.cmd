@echo off
setlocal EnableExtensions
rem Build both MaxsunRgb.exe and MaxsunRgb-cli.exe with the in-box C# 5 compiler.
rem No third-party SDK, NuGet package or runtime is needed.
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo [ERROR] csc.exe not found. .NET Framework 4.x is required.
  exit /b 1
)
if not exist "build" mkdir "build"

set "REFS=/r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xml.dll"
set "COMMON=/nologo /platform:anycpu /optimize+ /warn:4 %REFS% /win32manifest:admin.manifest /win32icon:assets\MaxsunRgb.ico"

"%CSC%" %COMMON% /target:winexe /main:MaxsunRgb.Program /out:build\MaxsunRgb.exe src\*.cs
if errorlevel 1 (
  echo [ERROR] GUI build failed.
  exit /b 1
)

"%CSC%" %COMMON% /target:exe /main:MaxsunRgb.Cli /out:build\MaxsunRgb-cli.exe src\*.cs
if errorlevel 1 (
  echo [ERROR] CLI build failed.
  exit /b 1
)

echo [OK] build\MaxsunRgb.exe
echo [OK] build\MaxsunRgb-cli.exe
endlocal
