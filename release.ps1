param(
    [string]$RepoName = "ApkForge",
    [switch]$SkipBuild,
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$owner = "Master202p-dev"
$authorName = "Master202p"
$authorEmail = "366976373+Master202p-dev@users.noreply.github.com"

$vFile = Join-Path $root "VERSION"
if (!(Test-Path $vFile)) { throw "VERSION file missing." }
$Version = (Get-Content $vFile -Raw -Encoding UTF8).Trim()
if ($Version -notmatch '^\d+\.\d$') { throw "VERSION must be in X.Y format (got '$Version')." }

$gh = Join-Path $env:USERPROFILE ".gemini\config\plugins\github\skills\github\scripts\gh.cmd"
if (!(Test-Path $gh)) {
    $cmd = Get-Command gh -ErrorAction SilentlyContinue
    if ($cmd) { $gh = $cmd.Source } else { throw "GitHub CLI (gh) not found." }
}

function Invoke-GhJson {
    param([string]$Method, [string]$Endpoint, [object]$BodyObj)
    $tmp = [System.IO.Path]::GetTempFileName()
    try {
        $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
        $json = $BodyObj | ConvertTo-Json -Depth 10 -Compress
        [System.IO.File]::WriteAllText($tmp, $json, $utf8NoBom)
        $out = & $gh api -X $Method $Endpoint --input $tmp 2>&1
        if ($LASTEXITCODE -ne 0) {
            throw "gh api $Method $Endpoint failed: $($out | Out-String)"
        }
        return ($out | Out-String | ConvertFrom-Json)
    }
    finally {
        Remove-Item $tmp -Force -ErrorAction SilentlyContinue
    }
}

# 1. Build & Tests
if (!$SkipBuild) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File "$root\build.ps1"
    if ($LASTEXITCODE -ne 0) { throw "build.ps1 failed." }
}
if (!$SkipTests) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File "$root\test-updater.ps1"
    if ($LASTEXITCODE -ne 0) { throw "test-updater.ps1 failed." }
}

# 2. Strict whitelist of clean source & docs files (NEVER .exe, .apk, .zip, backup/)
$whitelist = @(
    ".gitignore",
    "VERSION",
    "LICENSE",
    "README.md",
    "README.en.md",
    "CHANGELOG.md",
    "CHANGELOG.en.md",
    "RELEASE_MANUAL.md",
    "bump-version.ps1",
    "build-android.ps1",
    "build.ps1",
    "test-updater.ps1",
    "release.ps1",
    "build/app.manifest",
    "build/icon.ico",
    "build/setup.ico",
    "src/AssemblyInfo.cs",
    "src/IconGen.cs",
    "src/Lang.cs",
    "src/Models.cs",
    "src/AxmlPatcher.cs",
    "src/ApkCrypto.cs",
    "src/ApkBuilder.cs",
    "src/ProjectManager.cs",
    "src/PreviewServer.cs",
    "src/WebView2Host.cs",
    "src/Win32Helper.cs",
    "src/FunnelWindowAnimator.cs",
    "src/SoundFx.cs",
    "src/TelemetryScrubber.cs",
    "src/TelemetryClient.cs",
    "src/Dialogs.cs",
    "src/MainWindow.cs",
    "src/Program.cs",
    "src/Setup/SetupProgram.cs",
    "android/runtime/AndroidManifest.xml",
    "android/runtime/src/com/apkforge/runtime/MainActivity.java",
    "android/runtime/assets/apkforge_config.json",
    "android/runtime/assets/www/index.html",
    "android/studio/AndroidManifest.xml",
    "android/studio/src/com/apkforge/studio/AxmlPatcher.java",
    "android/studio/src/com/apkforge/studio/ApkSignerEngine.java",
    "android/studio/src/com/apkforge/studio/ApkBuilderCore.java",
    "android/studio/src/com/apkforge/studio/ApkFileProvider.java",
    "android/studio/src/com/apkforge/studio/StudioProjectStore.java",
    "android/studio/src/com/apkforge/studio/TelemetryClient.java",
    "android/studio/src/com/apkforge/studio/MainActivity.java",
    "android/studio/assets/studio/index.html",
    "docs/index.html",
    "docs/manifest.json",
    "docs/changelog.json",
    "docs/assets/icon.png",
    "docs/assets/setup-icon.png",
    "docs/assets/preview-app.png",
    "docs/assets/preview-app-en.png",
    "docs/assets/preview-app-light.png",
    "docs/assets/preview-code.png"
)

foreach ($rel in $whitelist) {
    $full = Join-Path $root ($rel -replace '/', '\')
    if (!(Test-Path $full)) { throw "Whitelisted file missing: $rel" }
}

# 3. Create public repo if missing
$prevEap = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
& $gh api "repos/$owner/$RepoName" *> $null
$repoExists = ($LASTEXITCODE -eq 0)
$ErrorActionPreference = $prevEap

if (!$repoExists) {
    Write-Host "Creating public repository $owner/$RepoName..." -ForegroundColor Cyan
    $null = Invoke-GhJson -Method "POST" -Endpoint "user/repos" -BodyObj ([ordered]@{
        name = $RepoName
        description = "ApkForge — Unlimited offline HTML-to-APK builder for Windows (.exe) and Android (.apk) with saved projects & version updates"
        homepage = "https://master202p-dev.github.io/$RepoName/"
        private = $false
        auto_init = $true
    })
    Start-Sleep -Seconds 2
}

# 4. Atomic Git Data API commit from Master202p noreply identity
$refInfo = & $gh api "repos/$owner/$RepoName/git/ref/heads/main" | Out-String | ConvertFrom-Json
$parentSha = $refInfo.object.sha

$treeItems = New-Object System.Collections.ArrayList
foreach ($rel in $whitelist) {
    $full = Join-Path $root ($rel -replace '/', '\')
    $b64 = [System.Convert]::ToBase64String([System.IO.File]::ReadAllBytes($full))
    $blobResp = Invoke-GhJson -Method "POST" -Endpoint "repos/$owner/$RepoName/git/blobs" -BodyObj ([ordered]@{
        content = $b64
        encoding = "base64"
    })
    $null = $treeItems.Add([ordered]@{ path = $rel; mode = "100644"; type = "blob"; sha = $blobResp.sha })
}

$treeResp = Invoke-GhJson -Method "POST" -Endpoint "repos/$owner/$RepoName/git/trees" -BodyObj ([ordered]@{ tree = $treeItems })
$parents = New-Object System.Collections.ArrayList
$null = $parents.Add($parentSha)
$commitResp = Invoke-GhJson -Method "POST" -Endpoint "repos/$owner/$RepoName/git/commits" -BodyObj ([ordered]@{
    message = "Release v${Version}: ApkForge (Windows .exe + Android .apk HTML-to-APK builder)"
    tree = $treeResp.sha
    parents = $parents
    author = [ordered]@{ name = $authorName; email = $authorEmail }
    committer = [ordered]@{ name = $authorName; email = $authorEmail }
})
$null = Invoke-GhJson -Method "PATCH" -Endpoint "repos/$owner/$RepoName/git/refs/heads/main" -BodyObj ([ordered]@{ sha = $commitResp.sha; force = $false })

# 5. Configure GitHub Pages (main / /docs)
$prevEap = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
& $gh api "repos/$owner/$RepoName/pages" *> $null
$pagesExists = ($LASTEXITCODE -eq 0)
$ErrorActionPreference = $prevEap
$pagesMethod = if ($pagesExists) { "PUT" } else { "POST" }
$null = Invoke-GhJson -Method $pagesMethod -Endpoint "repos/$owner/$RepoName/pages" -BodyObj ([ordered]@{
    source = [ordered]@{ branch = "main"; path = "/docs" }
})

# 6. Publish Bilingual GitHub Release vX.Y with Windows Setup, Windows Portable, Android APK, and manifest.json
$notesTmp = [System.IO.Path]::GetTempFileName()
$notes = @'
### Русский

**ApkForge v__VER__** — безлимитный офлайн-конструктор **HTML в APK** для **Windows (`.exe`)** и **Android (`.apk`)** с сохранением проектов, управлением версиями и пересборкой обновлений поверх установленного приложения.

- 🌐 **Сайт и журнал обновлений:** https://master202p-dev.github.io/__REPO__/
- 📜 **История изменений:** [CHANGELOG.md](https://github.com/__OWNER__/__REPO__/blob/main/CHANGELOG.md)
- 💻 **Windows:** `ApkForgeSetup.exe` (умный установщик без прав админа с проверкой `SHA-256` и защитой личных файлов) и автономный `ApkForge.exe`
- 📱 **Android:** `ApkForge.apk` — полноценная мобильная студия для сборки, обновления версий и установки APK прямо на телефоне
- 🔐 **Постоянные ключи RSA-2048 (v1 + v2):** каждый проект сохраняет свой ключ подписи и `Package ID` — при поднятии версии (`+0.1` / `+1.0`) новый APK обновляет приложение на телефоне без потери данных
- ✨ **Новое в v__VER__:** блок «Что сейчас собирается в APK» с быстрым выбором HTML/папки, живой Chromium-предпросмотр (Edge WebView2) на Windows, исправлен запуск `ApkForge.apk` на Android (POSIX-пути ассетов, API 24+, иконки `-v4`, права установки), починены все кнопки удаления, добавлены тихие звуки интерфейса и окно согласия Opt-In при первом запуске

---

### English

**ApkForge v__VER__** — unlimited offline **HTML-to-APK Builder** for **Windows (`.exe`)** and **Android (`.apk`)** with persistent projects, version bumping, and seamless in-place Android updates.

- 🌐 **Website & Devlog:** https://master202p-dev.github.io/__REPO__/?lang=en
- 📜 **Changelog:** [CHANGELOG.en.md](https://github.com/__OWNER__/__REPO__/blob/main/CHANGELOG.en.md)
- 💻 **Windows:** `ApkForgeSetup.exe` (smart zero-UAC installer with `SHA-256` verification & user file protection) and standalone `ApkForge.exe`
- 📱 **Android:** `ApkForge.apk` — full mobile studio to edit, bump versions, compile, and install APKs directly on Android phones
- 🔐 **Persistent RSA-2048 Signing (v1 + v2):** each project preserves its signing key and `Package ID` so rebuilt higher-version APKs install smoothly over previous versions without losing app data
- ✨ **What's new in v__VER__:** "Selected Project for APK Conversion" flow with one-click HTML/folder pickers, live Edge WebView2 Chromium preview on Windows, fixed Android `ApkForge.apk` launch (POSIX asset paths, API 24+, `-v4` icons, install permissions), fixed Delete flows on PC & Android, quiet procedural UI sounds, and first-launch Opt-In consent dialog
'@.Replace('__VER__', $Version).Replace('__REPO__', $RepoName).Replace('__OWNER__', $owner)

try {
    [System.IO.File]::WriteAllText($notesTmp, $notes, (New-Object System.Text.UTF8Encoding($false)))
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    & $gh release view "v$Version" -R "$owner/$RepoName" *> $null
    $relExists = ($LASTEXITCODE -eq 0)
    $ErrorActionPreference = $prevEap

    $assets = @(
        (Join-Path $root "dist\ApkForgeSetup.exe"),
        (Join-Path $root "dist\ApkForge.exe"),
        (Join-Path $root "dist\ApkForge.apk"),
        (Join-Path $root "docs\manifest.json")
    )

    if (!$relExists) {
        & $gh release create "v$Version" $assets -R "$owner/$RepoName" --title "ApkForge v$Version" --notes-file $notesTmp
        if ($LASTEXITCODE -ne 0) { throw "gh release create failed." }
    } else {
        & $gh release edit "v$Version" -R "$owner/$RepoName" --title "ApkForge v$Version" --notes-file $notesTmp
        & $gh release upload "v$Version" $assets -R "$owner/$RepoName" --clobber
        if ($LASTEXITCODE -ne 0) { throw "gh release upload failed." }
    }
}
finally {
    Remove-Item $notesTmp -Force -ErrorAction SilentlyContinue
}

Write-Host "RELEASE v$Version PUBLISHED! Site: https://master202p-dev.github.io/$RepoName/" -ForegroundColor Green
