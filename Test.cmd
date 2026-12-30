@echo off
setlocal
cd /d "%~dp0" || exit /b 1
call Build.cmd || exit /b 1
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "OUT=%TEMP%\ZapretDesk-tests-%RANDOM%-%RANDOM%"
mkdir "%OUT%" || exit /b 1
echo Test directory: "%OUT%"
set "CASES=Check Ownership"
if /i "%~1"=="gui" set "CASES=PopupTest TrayTests"
if /i "%~1"=="update" set "CASES=Update"
for %%C in (%CASES%) do (
  "%CSC%" /nologo /codepage:65001 /optimize+ /platform:x64 /r:System.Net.Http.dll /r:System.IO.Compression.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /nowarn:0649 /target:exe /main:%%C "/out:%OUT%\%%C.exe" /win32icon:src\Desk.ico src\Release.cs src\Checks.cs src\Desk.cs tests\*.cs
  if errorlevel 1 exit /b 1
  pushd "%OUT%" || exit /b 1
  "%%C.exe"
  if errorlevel 1 exit /b 1
  popd
)
echo Tests passed.
