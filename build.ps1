# Builds HallowCapture.exe with the C# compiler that ships with Windows (.NET Framework 4.8) - nothing to install.
#   .\build.ps1          the app
#   .\build.ps1 -Tests   also tests\CaptureTests.exe (privacy filters, encrypted history store, editor operations, hotkey defaults,
#                        file naming, pipe / status contents, 1.1: stitching, GIF / MP4 writers, redact matcher, history grouping,
#                        DPI manifest, 1.2: library scan / search, encrypted OCR index, lazy indexer, thumbnails off the UI thread,
#                        Copy for Discord (JPG, MP4 / GIF re-encode), Hallow Paint button, 1.4: sound mixer / AAC (a made-up tone, never a
#                        device), trim, GIF export and its estimate, highlight box / text label, Copy path, 1.5: quick cut (generated MP4s), sound
#                        device picker (made-up device lists), column stitching (made-up wide pictures), 1.6: frame-exact quick cut,
#                        device following (made-up sources), file comment, scroll back, excluded apps, other folders (made-up), 1.7: OCR language
#                        (made-up lists), own words to hide (made-up) - with a fake clipboard, a made-up screen
#                        and a fake Recycle Bin, never the real ones)
param([switch]$Tests)
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
$wm = "$env:WINDIR\System32\WinMetadata"
$src = Join-Path $PSScriptRoot 'src'
$out = Join-Path $PSScriptRoot 'HallowCapture.exe'
$refs = "$wpf\PresentationFramework.dll", "$wpf\PresentationCore.dll", "$wpf\WindowsBase.dll", "$wpf\UIAutomationProvider.dll", "$wpf\UIAutomationTypes.dll", "$fw\System.Xaml.dll",
    "$fw\System.Windows.Forms.dll", "$fw\System.Drawing.dll", "$fw\System.Runtime.Serialization.dll", "$fw\System.Core.dll", "$fw\System.IO.Compression.dll", "$fw\System.IO.Compression.FileSystem.dll",
    "$fw\System.Web.Extensions.dll", "$fw\System.Security.dll", "$fw\System.Runtime.dll", "$fw\Microsoft.VisualBasic.dll", "$fw\System.Runtime.WindowsRuntime.dll",
    "$wm\Windows.Foundation.winmd", "$wm\Windows.Media.winmd", "$wm\Windows.Graphics.winmd", "$wm\Windows.Storage.winmd", "$wm\Windows.Globalization.winmd"   # Windows' OCR (Windows.Media.Ocr)
# app.manifest: per-monitor DPI aware v2 (embedded); app.config -> HallowCapture.exe.config: WPF's per-monitor DPI switch
$common = @('/nologo', '/optimize+', "/win32icon:$src\hallow.ico", "/win32manifest:$src\app.manifest", "/resource:$src\Theme.xaml,HallowCapture.Theme.xaml", "/resource:$src\hallow.ico,HallowCapture.hallow.ico") + ($refs | ForEach-Object { "/reference:$_" })
$files = Get-ChildItem $src -Filter *.cs | ForEach-Object FullName
& "$fw\csc.exe" @($common + @('/target:winexe', "/out:$out") + $files)
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
Copy-Item (Join-Path $src 'app.config') "$out.config" -Force
# the release folder gets the same two files (INSTALL.bat copies both)
$pkg = Join-Path $PSScriptRoot 'package'
if (Test-Path $pkg) { Copy-Item $out $pkg -Force; Copy-Item "$out.config" $pkg -Force }
"Built $out ($([math]::Round((Get-Item $out).Length / 1KB)) KB) + HallowCapture.exe.config"
if ($Tests) {
    $t = Join-Path $PSScriptRoot 'tests\CaptureTests.exe'
    & "$fw\csc.exe" @($common + @('/target:exe', "/out:$t", '/main:HallowCapture.Tests.Run') + $files + (Get-ChildItem (Join-Path $PSScriptRoot 'tests') -Filter *.cs | ForEach-Object FullName))
    if ($LASTEXITCODE -ne 0) { throw "Test build failed" }
    "Built $t"
}
