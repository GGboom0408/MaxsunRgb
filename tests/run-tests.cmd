@echo off
setlocal EnableExtensions
rem Headless regression suite. Uses an in-memory fake USB transport only;
rem it never opens, writes, or probes a real lighting controller.
cd /d "%~dp0\.."

rem Always rebuild: a stale binary must never make the suite look green.
call build.cmd
if errorlevel 1 exit /b 1

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo [ERROR] csc.exe not found. .NET Framework 4.x is required.
  exit /b 1
)
"%CSC%" /nologo /target:exe /platform:anycpu /optimize+ ^
  /out:"%CD%\build\Verification.exe" ^
  /r:"%CD%\build\MaxsunRgb-cli.exe" ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xml.dll ^
  "%CD%\tests\Verification.cs" "%CD%\tests\VerificationRuntime.cs" "%CD%\tests\VerificationCli.cs" "%CD%\tests\VerificationAllocation.cs"
if errorlevel 1 (
  echo [ERROR] Verification build failed.
  exit /b 1
)

"%CD%\build\Verification.exe"
exit /b %ERRORLEVEL%
