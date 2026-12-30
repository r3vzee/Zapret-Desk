@echo off
setlocal
cd /d "%~dp0" || exit /b 1
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo .NET Framework 4.8 x64 is required.
  exit /b 1
)
"%CSC%" /nologo /codepage:65001 /optimize+ /platform:x64 /r:System.Net.Http.dll /r:System.IO.Compression.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /nowarn:0649 /target:winexe "/out:Zapret Desk.exe" /win32icon:src\Desk.ico src\Release.cs src\Checks.cs src\Desk.cs
if errorlevel 1 exit /b 1
echo Built Zapret Desk.exe
