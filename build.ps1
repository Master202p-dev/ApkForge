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
    "$root\src\Win32Helper.cs",
    "$root\src\FunnelWindowAnimator.cs",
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
        "Безлимитный офлайн-конструктор HTML в APK под Windows (.exe) и Android (.apk): неограниченное число проектов и сборок без облака и ограничений",
        "Сохранение проектов с постоянным ключом подписи RSA-2048 (v1 + v2): смена версии (+0.1 / +1.0, автоинкремент Version Code) и пересборка устанавливают обновление поверх старого приложения без потери данных",
        "Студия иконки (загрузка PNG/JPG или генератор с градиентом), многофайловые веб-проекты (HTML/CSS/JS/папки/ZIP), режим URL с офлайн-заглушкой, разрешения AndroidManifest и живой мобильный предпросмотр",
        "Кроссплатформенный перенос проектов (.apkforge.zip) с сохранением ключа между Windows и Android, GPU-воронка Funnel Warp, перетаскивание 1:1 и умный установщик с SHA-256"
    )
    notes_en = @(
        "Unlimited offline HTML-to-APK builder for Windows (.exe) and Android (.apk): zero project or build limits, 100% local compilation",
        "Persistent saved projects with dedicated RSA-2048 signing keys (v1 + v2): bump version (+0.1 / +1.0 with Version Code increment) and rebuild seamless in-place Android updates without losing app data",
        "Built-in Icon Studio (PNG/JPG upload or custom gradient badge generator), multi-file web projects (HTML/CSS/JS/folders/ZIP), URL wrapper with offline fallback, binary AndroidManifest permissions, and live mobile preview",
        "Portable cross-platform project archives (.apkforge.zip) preserving signing keys between Windows and Android, GPU Funnel Warp window transitions, 1:1 DragMove, and SHA-256 verified installer"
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
