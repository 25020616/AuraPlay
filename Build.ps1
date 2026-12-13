$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$src  = Join-Path $root 'src'

New-Item -ItemType Directory -Path $dist -Force | Out-Null

# Locate Roslyn C# compiler (VS BuildTools) or fallback to .NET Framework 4.8 csc.exe
$roslynCsc = "C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe"
$fxCsc     = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$csc       = if (Test-Path $roslynCsc) { $roslynCsc } else { $fxCsc }
$fxRef     = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
$winMeta   = Join-Path $env:WINDIR "System32\WinMetadata"

Write-Host "Using C# compiler: $csc"

# Use custom Option 3 Spatial "A" Liquid-Glass multi-resolution icon (16..256px)
$icoPath = Join-Path $root 'assets\auraplay.ico'
if (-not (Test-Path $icoPath)) { throw "Missing icon asset: $icoPath" }

$outExe = Join-Path $dist "AuraPlay.exe"
$sources = @(
    (Join-Path $src "Models.cs"),
    (Join-Path $src "NativeWin32.cs"),
    (Join-Path $src "AudioAnalyzer.cs"),
    (Join-Path $src "AudioBooster.cs"),
    (Join-Path $src "SpotifyBridge.cs"),
    (Join-Path $src "SpotifyConnectService.cs"),
    (Join-Path $src "MetadataService.cs"),
    (Join-Path $src "WebViewHostHelper.cs"),
    (Join-Path $src "DesktopWallpaperForm.cs"),
    (Join-Path $src "MiniPlayerForm.cs"),
    (Join-Path $src "StageForm.cs"),
    (Join-Path $src "Program.cs")
)

$wv2Core  = Join-Path $dist "Microsoft.Web.WebView2.Core.dll"
$wv2Forms = Join-Path $dist "Microsoft.Web.WebView2.WinForms.dll"

Write-Host "Building AuraPlay.exe..."
& $csc /nologo /target:winexe /platform:x64 /optimize+ /langversion:latest /codepage:65001 /utf8output `
    "/out:$outExe" "/win32icon:$icoPath" "/resource:$icoPath,auraplay.ico" `
    "/lib:$fxRef" `
    /reference:mscorlib.dll /reference:System.dll /reference:System.Core.dll /reference:System.Runtime.dll `
    /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll `
    "/reference:$fxRef\WPF\WindowsBase.dll" `
    "/reference:$fxRef\WPF\UIAutomationClient.dll" `
    "/reference:$fxRef\WPF\UIAutomationTypes.dll" `
    "/reference:$winMeta\Windows.Foundation.winmd" `
    "/reference:$winMeta\Windows.Media.winmd" `
    "/reference:$winMeta\Windows.Storage.winmd" `
    "/reference:$wv2Core" "/reference:$wv2Forms" `
    @sources

if ($LASTEXITCODE -ne 0) { throw "AuraPlay.exe build failed!" }

Write-Host "`nBUILD SUCCESS!"
Get-ChildItem $dist | Select-Object Name, Length
