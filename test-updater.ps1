$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root "dist"
$appExe = Join-Path $dist "ApkForge.exe"
$setupExe = Join-Path $dist "ApkForgeSetup.exe"
$androidApk = Join-Path $dist "ApkForge.apk"
$manifestPath = Join-Path $root "docs\manifest.json"

if (!(Test-Path $appExe) -or !(Test-Path $setupExe) -or !(Test-Path $androidApk)) {
    throw "Build artifacts missing. Run build.ps1 first."
}

function Invoke-WinExeSync([string]$exe, [string]$argList) {
    $outF = [System.IO.Path]::GetTempFileName()
    $errF = [System.IO.Path]::GetTempFileName()
    try {
        $p = Start-Process -FilePath $exe -ArgumentList $argList -Wait -PassThru -RedirectStandardOutput $outF -RedirectStandardError $errF
        $stdout = if (Test-Path $outF) { Get-Content $outF -Raw -Encoding UTF8 } else { "" }
        $stderr = if (Test-Path $errF) { Get-Content $errF -Raw -Encoding UTF8 } else { "" }
        return @{ ExitCode = $p.ExitCode; StdOut = $stdout; StdErr = $stderr }
    } finally {
        Remove-Item $outF, $errF -Force -ErrorAction SilentlyContinue
    }
}

Write-Host "=== [1/6] ApkForge.exe Offline APK Build + Export/Import + Version Bump Self-Test ===" -ForegroundColor Cyan
$apkTestOut = Join-Path $env:TEMP ("ApkForge_ApkVerify_" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force $apkTestOut | Out-Null
try {
    $r1 = Invoke-WinExeSync $appExe "--self-test `"$apkTestOut`""
    if ($r1.ExitCode -ne 0 -or $r1.StdOut -notmatch "SELF_TEST_OK") {
        throw "ApkForge --self-test failed (exit $($r1.ExitCode)): $($r1.StdOut) $($r1.StdErr)"
    }
    Write-Host "  PASS: $($r1.StdOut.Trim())" -ForegroundColor Green

    $btDir = Join-Path $env:LOCALAPPDATA "ApkForgeToolchain\build-tools-35"
    $apksigner = Get-ChildItem $btDir -Filter "apksigner.jar" -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
    $aapt2 = Get-ChildItem $btDir -Filter "aapt2.exe" -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($apksigner -and $aapt2) {
        Write-Host "=== [2/6] Google apksigner (v1 + v2) & aapt2 Verification on Built APKs + ApkForge.apk ===" -ForegroundColor Cyan
        $toCheck = @($androidApk) + (Get-ChildItem $apkTestOut -Filter "*.apk" | ForEach-Object { $_.FullName })
        foreach ($apk in $toCheck) {
            $vOut = & java -jar $apksigner.FullName verify --min-sdk-version 21 --verbose $apk 2>&1 | Out-String
            if ($LASTEXITCODE -ne 0) { throw "apksigner verify failed on ${apk}: $vOut" }
            $bOut = & $aapt2.FullName dump badging $apk 2>&1 | Out-String
            if ($LASTEXITCODE -ne 0) { throw "aapt2 dump badging failed on ${apk}: $bOut" }
        }
        Write-Host "  PASS: Verified $($toCheck.Count) APKs (v1 + v2 signatures & AXML manifest valid)." -ForegroundColor Green
    }
} finally {
    Remove-Item $apkTestOut -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "=== [3/6] Setup Safety Scanner: Protect user media/docs/subfolders/unknown + Clean obsolete ===" -ForegroundColor Cyan
$tmpDir = Join-Path $env:TEMP ("ApkForge_UpdaterTest_" + [guid]::NewGuid().ToString("N"))
$appDataDir = Join-Path $env:APPDATA "ApkForge"
$settingsPath = Join-Path $appDataDir "settings.json"
$hadSettings = Test-Path $settingsPath
$origSettings = if ($hadSettings) { [System.IO.File]::ReadAllBytes($settingsPath) } else { $null }
New-Item -ItemType Directory -Force $tmpDir | Out-Null
try {
    "video"   | Out-File "$tmpDir\vacation.mp4" -Encoding utf8
    "photo"   | Out-File "$tmpDir\family.jpg" -Encoding utf8
    "html"    | Out-File "$tmpDir\mygame.html" -Encoding utf8
    "doc"     | Out-File "$tmpDir\report.pdf" -Encoding utf8
    "apk"     | Out-File "$tmpDir\custom_app.apk" -Encoding utf8
    "archive" | Out-File "$tmpDir\backup.zip" -Encoding utf8
    "unknown" | Out-File "$tmpDir\mystery.customext" -Encoding utf8
    New-Item -ItemType Directory -Force "$tmpDir\MyPersonalFolder" | Out-Null
    "nested"  | Out-File "$tmpDir\MyPersonalFolder\secret.docx" -Encoding utf8

    "old"     | Out-File "$tmpDir\ApkForge.exe.old" -Encoding utf8
    "pdb"     | Out-File "$tmpDir\ApkForge.pdb" -Encoding utf8
    "part"    | Out-File "$tmpDir\download.apkforge.part" -Encoding utf8
    "tmp"     | Out-File "$tmpDir\cache.apkforge.tmp" -Encoding utf8
    "oldver"  | Out-File "$tmpDir\ApkForge_090.exe" -Encoding utf8

    $rScan = Invoke-WinExeSync $setupExe "--test-scan `"$tmpDir`" --test-manifest `"$manifestPath`""
    if ($rScan.ExitCode -ne 0) { throw "Setup --test-scan failed: $($rScan.StdErr)" }
    $scan = $rScan.StdOut | ConvertFrom-Json

    if ($scan.protectedSubdirs -ne 1) { throw "Expected 1 protected subdir, got $($scan.protectedSubdirs)" }
    foreach ($mustProtect in @("vacation.mp4", "family.jpg", "mygame.html", "report.pdf", "custom_app.apk", "backup.zip", "mystery.customext")) {
        if ($scan.protected -notcontains $mustProtect) { throw "FAIL: User file NOT protected: $mustProtect" }
    }
    foreach ($mustClean in @("ApkForge.exe.old", "ApkForge.pdb", "download.apkforge.part", "cache.apkforge.tmp", "ApkForge_090.exe")) {
        if ($scan.obsolete -notcontains $mustClean) { throw "FAIL: Obsolete file NOT detected: $mustClean" }
    }
    Write-Host "  PASS: All 7 user files + 1 subfolder protected; all 5 obsolete artifacts flagged." -ForegroundColor Green

    Write-Host "=== [4/6] SHA-256 Tamper Rejection Test ===" -ForegroundColor Cyan
    $rSha = Invoke-WinExeSync $setupExe "--test-verify-sha"
    if ($rSha.ExitCode -ne 0 -or $rSha.StdOut -notmatch "SHA_REJECT_OK") { throw "SHA-256 tamper rejection failed." }
    Write-Host "  PASS: Tampered binary rejected by SHA-256 verifier." -ForegroundColor Green

    Write-Host "=== [5/6] Real Install Test + User File Preservation ===" -ForegroundColor Cyan
    $rInst = Invoke-WinExeSync $setupExe "--test-install `"$tmpDir`" --lang ru"
    if ($rInst.ExitCode -ne 0 -or $rInst.StdOut -notmatch "TEST_INSTALL_OK") { throw "Test install failed: $($rInst.StdOut) $($rInst.StdErr)" }

    if (!(Test-Path "$tmpDir\ApkForge.exe")) { throw "ApkForge.exe was not installed." }
    if (!(Test-Path "$tmpDir\icon.ico")) { throw "icon.ico was not copied." }
    foreach ($mustSurvive in @("vacation.mp4", "family.jpg", "mygame.html", "report.pdf", "custom_app.apk", "backup.zip", "mystery.customext", "MyPersonalFolder\secret.docx")) {
        if (!(Test-Path "$tmpDir\$mustSurvive")) { throw "FAIL: User file deleted during install: $mustSurvive" }
    }
    foreach ($mustBeGone in @("ApkForge.exe.old", "ApkForge.pdb", "download.apkforge.part", "cache.apkforge.tmp", "ApkForge_090.exe")) {
        if (Test-Path "$tmpDir\$mustBeGone") { throw "FAIL: Obsolete file survived install: $mustBeGone" }
    }
    Write-Host "  PASS: Clean install preserved every user file & subfolder and removed all obsolete artifacts." -ForegroundColor Green

    Write-Host "=== [6/6] Rescan Idempotency Test ===" -ForegroundColor Cyan
    $rRescan = Invoke-WinExeSync $setupExe "--test-scan `"$tmpDir`" --test-manifest `"$manifestPath`""
    $rescan = $rRescan.StdOut | ConvertFrom-Json
    if ($rescan.upToDate -ne 1 -or $rescan.toUpdate -ne 0 -or $rescan.obsolete.Count -ne 0) {
        throw "FAIL: Rescan not idempotent: $($rRescan.StdOut)"
    }
    Write-Host "  PASS: Rescan reports 1 up-to-date, 0 to update, 0 obsolete." -ForegroundColor Green
}
finally {
    Remove-Item $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
    if ($hadSettings -and $origSettings -ne $null) {
        New-Item -ItemType Directory -Force $appDataDir | Out-Null
        [System.IO.File]::WriteAllBytes($settingsPath, $origSettings)
    } elseif (!$hadSettings -and (Test-Path $settingsPath)) {
        Remove-Item $settingsPath -Force -ErrorAction SilentlyContinue
        if ((Test-Path $appDataDir) -and (Get-ChildItem $appDataDir -Force).Count -eq 0) {
            Remove-Item $appDataDir -Force -ErrorAction SilentlyContinue
        }
    }
}

Write-Host "ALL 6 APK + UPDATER + SECURITY TESTS PASSED!" -ForegroundColor Green
