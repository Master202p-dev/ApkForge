param(
    [switch]$RegenIcons,
    [switch]$SkipAndroid
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
$csc = "$fw\csc.exe"
$dist = Join-Path $root "dist"
$buildDir = Join-Path $root "build"
$docsDir = Join-Path $root "docs"
$assetsDir = Join-Path $docsDir "assets"

# Read single source of truth VERSION (strictly X.Y)
$vFile = Join-Path $root "VERSION"
if (!(Test-Path $vFile)) { throw "VERSION file missing in repo root." }
$Version = (Get-Content $vFile -Raw -Encoding UTF8).Trim()
if ($Version -notmatch '^\d+\.\d$') { throw "VERSION must be in X.Y format (got '$Version')." }
$asmVer = "$Version.0.0"

New-Item -ItemType Directory -Force $dist, $buildDir, $assetsDir | Out-Null
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

# 0. Generate src/VersionInfo.g.cs from VERSION
$verCs = @"
using System.Reflection;

[assembly: AssemblyVersion("$asmVer")]
[assembly: AssemblyFileVersion("$asmVer")]

namespace ApkForge
{
    public static class VersionInfo
    {
        public const string Current = "$Version";
    }
}
"@
[System.IO.File]::WriteAllText((Join-Path $root "src\VersionInfo.g.cs"), $verCs, $utf8NoBom)

# 1. Generate icons if missing or forced
if ($RegenIcons -or !(Test-Path "$buildDir\icon.ico") -or !(Test-Path "$buildDir\setup.ico") -or !(Test-Path "$assetsDir\icon.png")) {
    Write-Host "[1/6] Generating icons..." -ForegroundColor Cyan
    $iconExe = Join-Path $dist "IconGen.exe"
    & $csc /nologo /target:exe /out:$iconExe /r:System.Drawing.dll "$root\src\IconGen.cs"
    if ($LASTEXITCODE -ne 0) { throw "IconGen compilation failed." }
    & $iconExe $root
    if ($LASTEXITCODE -ne 0) { throw "IconGen execution failed." }
    Remove-Item $iconExe -Force -ErrorAction SilentlyContinue
} else {
    Write-Host "[1/6] Icons already present." -ForegroundColor DarkGray
}

# 2. Build Android template-runtime.apk + ApkForge.apk
if (!$SkipAndroid -or !(Test-Path "$buildDir\template-runtime.apk") -or !(Test-Path "$dist\ApkForge.apk")) {
    Write-Host "[2/6] Building Android runtime & ApkForge.apk v$Version..." -ForegroundColor Cyan
    & powershell -NoProfile -ExecutionPolicy Bypass -File "$root\build-android.ps1" -SkipIcons
    if ($LASTEXITCODE -ne 0) { throw "build-android.ps1 failed." }
} else {
    Write-Host "[2/6] Reusing existing Android APKs." -ForegroundColor DarkGray
}

$apkPath = Join-Path $dist "ApkForge.apk"
$apkSha = (Get-FileHash -Path $apkPath -Algorithm SHA256).Hash.ToLowerInvariant()
$apkSize = (Get-Item $apkPath).Length

# 3. Compile ApkForge.exe (Windows WPF .NET 4.x, strictly C# 5)
Write-Host "[3/6] Compiling ApkForge.exe v$Version..." -ForegroundColor Cyan
$appExe = Join-Path $dist "ApkForge.exe"
$refs = @(
    "/r:$wpf\WindowsBase.dll",
    "/r:$wpf\PresentationCore.dll",
    "/r:$wpf\PresentationFramework.dll",
    "/r:$fw\System.Xaml.dll",
    "/r:$fw\System.Drawing.dll",
    "/r:$fw\System.Windows.Forms.dll",
    "/r:$fw\System.Web.Extensions.dll",
    "/r:$fw\System.IO.Compression.dll",
    "/r:$fw\System.IO.Compression.FileSystem.dll",
    "/r:$fw\System.Security.dll",
    "/r:$fw\System.Xml.dll",
    "/r:$fw\System.Core.dll"
)
$sources = @(
    "$root\src\AssemblyInfo.cs",
    "$root\src\VersionInfo.g.cs",
    "$root\src\Lang.cs",
    "$root\src\Models.cs",
    "$root\src\AxmlPatcher.cs",
    "$root\src\ApkCrypto.cs",
    "$root\src\ApkBuilder.cs",
    "$root\src\ProjectManager.cs",
    "$root\src\PreviewServer.cs",
    "$root\src\WebView2Host.cs",
    "$root\src\Win32Helper.cs",
    "$root\src\FunnelWindowAnimator.cs",
    "$root\src\SoundFx.cs",
    "$root\src\TelemetryScrubber.cs",
    "$root\src\TelemetryClient.cs",
    "$root\src\Dialogs.cs",
    "$root\src\MainWindow.cs",
    "$root\src\Program.cs"
)

& $csc /nologo /target:winexe /optimize+ /platform:anycpu /utf8output `
    /out:$appExe `
    /win32icon:"$buildDir\icon.ico" `
    /win32manifest:"$buildDir\app.manifest" `
    "/resource:$buildDir\icon.ico,icon.ico" `
    "/resource:$buildDir\template-runtime.apk,template-runtime.apk" `
    $refs $sources
if ($LASTEXITCODE -ne 0) { throw "ApkForge.exe compilation failed." }

$appSha = (Get-FileHash -Path $appExe -Algorithm SHA256).Hash.ToLowerInvariant()
$appSize = (Get-Item $appExe).Length
Write-Host "  -> ApkForge.exe: $appSize bytes | SHA-256: $appSha" -ForegroundColor Green

# 4. Write interim manifest.json (needed to embed inside ApkForgeSetup.exe)
Write-Host "[4/6] Generating docs/manifest.json..." -ForegroundColor Cyan
$releasedDate = (Get-Date).ToString("yyyy-MM-dd")
$manifestObj = [ordered]@{
    app = "ApkForge"
    version = $Version
    released = $releasedDate
    siteUrl = "https://Master202p-dev.github.io/ApkForge/"
    repoUrl = "https://github.com/Master202p-dev/ApkForge"
    installerUrl = "https://github.com/Master202p-dev/ApkForge/releases/download/v$Version/ApkForgeSetup.exe"
    installerSize = 0
    installerSha256 = ""
    androidApkUrl = "https://github.com/Master202p-dev/ApkForge/releases/download/v$Version/ApkForge.apk"
    androidApkSize = $apkSize
    androidApkSha256 = $apkSha
    notes = @(
        "Блок «Что сейчас собирается в APK» с выбором проекта и быстрыми кнопками «Выбрать HTML-файл → в APK» и «Выбрать папку сайта → в APK»",
        "Полноценный живой Chromium-предпросмотр (Edge WebView2) на Windows и полноэкранный предпросмотр на Android",
        "Исправлены запуск ApkForge.apk на Android (Not Found, Android 7.0+ API 24+, иконки -v4, права установки) и все кнопки удаления проектов и файлов",
        "Обновлённая графика и анимации (GlassComboBox, SVG-иконки, 5 этапов сборки), мягкие тихие звуки, окно Opt-In при первом запуске и команда /sendlogs"
    )
    notes_en = @(
        "Selected Project for APK Conversion panel with custom GlassComboBox selector and one-click Pick HTML File / Pick Site Folder buttons",
        "Rebuilt live Chromium preview (Edge WebView2) on Windows with window.ApkForge bridge plus fullscreen native preview on Android",
        "Fixed ApkForge.apk launch on Android (Not Found, Android 7.0+ API 24+, -v4 icons, install permission) and all project/file Delete buttons",
        "Upgraded glass visuals & animations, whisper-quiet UI sounds, first-launch Opt-In consent dialog, and detailed anonymous action logs (/sendlogs)"
    )
    files = @(
        [ordered]@{
            name = "ApkForge.exe"
            sha256 = $appSha
            size = $appSize
            url = "https://github.com/Master202p-dev/ApkForge/releases/download/v$Version/ApkForge.exe"
            required = $true
        }
    )
    obsoleteFiles = @(
        "ApkForge.exe.old", "ApkForge.pdb", "ApkForge_old.exe", "update.tmp", "ApkForge.tmp"
    )
    obsoletePatterns = @(
        "ApkForge_*.exe", "*.apkforge.tmp", "*.apkforge.part", "*.apkforge.bak"
    )
}
$manifestPath = Join-Path $docsDir "manifest.json"
[System.IO.File]::WriteAllText($manifestPath, ($manifestObj | ConvertTo-Json -Depth 6), $utf8NoBom)

# 5. Compile ApkForgeSetup.exe
Write-Host "[5/6] Compiling ApkForgeSetup.exe..." -ForegroundColor Cyan
$setupExe = Join-Path $dist "ApkForgeSetup.exe"
$setupRefs = @(
    "/r:$wpf\WindowsBase.dll",
    "/r:$wpf\PresentationCore.dll",
    "/r:$wpf\PresentationFramework.dll",
    "/r:$fw\System.Xaml.dll",
    "/r:$fw\System.Drawing.dll",
    "/r:$fw\System.Windows.Forms.dll",
    "/r:$fw\System.Web.Extensions.dll",
    "/r:$fw\System.Core.dll"
)
& $csc /nologo /target:winexe /optimize+ /platform:anycpu /utf8output `
    /out:$setupExe `
    /win32icon:"$buildDir\setup.ico" `
    /win32manifest:"$buildDir\app.manifest" `
    "/resource:$appExe,ApkForge.exe" `
    "/resource:$buildDir\icon.ico,icon.ico" `
    "/resource:$manifestPath,manifest.json" `
    $setupRefs "$root\src\VersionInfo.g.cs" "$root\src\FunnelWindowAnimator.cs" "$root\src\Setup\SetupProgram.cs"
if ($LASTEXITCODE -ne 0) { throw "ApkForgeSetup.exe compilation failed." }

$setupSha = (Get-FileHash -Path $setupExe -Algorithm SHA256).Hash.ToLowerInvariant()
$setupSize = (Get-Item $setupExe).Length
Write-Host "  -> ApkForgeSetup.exe: $setupSize bytes | SHA-256: $setupSha" -ForegroundColor Green

# 6. Finalize docs/manifest.json with final installer size & SHA-256
Write-Host "[6/6] Finalizing docs/manifest.json..." -ForegroundColor Cyan
$manifestObj.installerSize = $setupSize
$manifestObj.installerSha256 = $setupSha
[System.IO.File]::WriteAllText($manifestPath, ($manifestObj | ConvertTo-Json -Depth 6), $utf8NoBom)

Write-Host "BUILD COMPLETE! dist\ApkForge.exe, dist\ApkForgeSetup.exe, dist\ApkForge.apk ready (v$Version)." -ForegroundColor Green
