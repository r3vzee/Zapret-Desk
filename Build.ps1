$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
Add-Type -AssemblyName System.Drawing
$bmp=[Drawing.Bitmap]::new(64,64)
$graphics=[Drawing.Graphics]::FromImage($bmp)
$graphics.SmoothingMode="AntiAlias"
$graphics.Clear([Drawing.Color]::FromArgb(21,23,24))
$pen=[Drawing.Pen]::new([Drawing.Color]::FromArgb(163,236,206),6)
$pen.StartCap="Round"
$pen.EndCap="Round"
$graphics.DrawLines($pen,[Drawing.Point[]]@([Drawing.Point]::new(17,19),[Drawing.Point]::new(46,19),[Drawing.Point]::new(18,45),[Drawing.Point]::new(47,45)))
$icon=[Drawing.Icon]::FromHandle($bmp.GetHicon())
$stream=[IO.File]::Create((Join-Path $PSScriptRoot 'src\Desk.ico'))
$icon.Save($stream)
$stream.Dispose()
$icon.Dispose()
$pen.Dispose()
$graphics.Dispose()
$bmp.Dispose()
$compiler=Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$refs=@('/nologo','/codepage:65001','/optimize+','/platform:x64','/r:System.Net.Http.dll','/r:System.IO.Compression.dll','/r:System.Web.Extensions.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/nowarn:0649')
& $compiler @refs /target:winexe '/out:Zapret Desk.exe' /win32icon:src\Desk.ico src\Release.cs src\Checks.cs src\Desk.cs
if($LASTEXITCODE){throw 'Compilation failed'}
Get-Item -LiteralPath '.\Zapret Desk.exe' | Select-Object FullName,Length
