@echo off
setlocal
rem Build MaxsunRgb.exe from sources using the .NET Framework C# compiler.

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo [ERROR] csc.exe not found. .NET Framework 4.x is required.
  exit /b 1
)

if not exist "build" mkdir "build"

"%CSC%" /nologo /target:winexe /out:"build\MaxsunRgb.exe" ^
  /win32manifest:"admin.manifest" ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
  src\*.cs

if errorlevel 1 (
  echo [ERROR] Build failed.
  exit /b 1
)
echo [OK] build\MaxsunRgb.exe
endlocal
