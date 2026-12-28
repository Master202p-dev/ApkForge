param(
    [switch]$RuntimeOnly,
    [switch]$SkipIcons
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.Net.ServicePointManager]::SecurityProtocol = [System.Net.SecurityProtocolType]::Tls12
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$csc = "$fw\csc.exe"
$distDir = Join-Path $root "dist"
$buildDir = Join-Path $root "build"
$androidBuildDir = Join-Path $root "android\build"
$toolchainDir = Join-Path $env:LOCALAPPDATA "ApkForgeToolchain"

$vFile = Join-Path $root "VERSION"
if (!(Test-Path $vFile)) { throw "VERSION file missing." }
$Version = (Get-Content $vFile -Raw -Encoding UTF8).Trim()
if ($Version -notmatch '^(\d+)\.(\d)$') { throw "VERSION must be in X.Y format (got '$Version')." }
$verMajor = [int]$Matches[1]
$verMinor = [int]$Matches[2]
$VersionCode = $verMajor * 10 + $verMinor

New-Item -ItemType Directory -Force $distDir, $buildDir, $androidBuildDir, $toolchainDir | Out-Null

# 0. Ensure Icons exist
if (!$SkipIcons -and (!(Test-Path "$root\android\runtime\res\mipmap-xxxhdpi\ic_launcher.png") -or !(Test-Path "$buildDir\icon.ico"))) {
    Write-Host "[Android 0/4] Generating icons via IconGen.cs..." -ForegroundColor Cyan
    $iconExe = Join-Path $androidBuildDir "IconGen.exe"
    & $csc /nologo /target:exe /out:$iconExe /r:System.Drawing.dll "$root\src\IconGen.cs"
    if ($LASTEXITCODE -ne 0) { throw "IconGen compilation failed." }
    & $iconExe $root
    if ($LASTEXITCODE -ne 0) { throw "IconGen execution failed." }
    Remove-Item $iconExe -Force -ErrorAction SilentlyContinue
}

# 1. Ensure Android Build-Tools 35 (JDK 21 compatible d8/apksigner) & Platform 34 (android.jar) are cached in %LOCALAPPDATA%\ApkForgeToolchain
$btDir = Join-Path $toolchainDir "build-tools-35"
$plDir = Join-Path $toolchainDir "platform-34"
$aapt2 = Join-Path $btDir "android-14\aapt2.exe"
$d8Jar = Join-Path $btDir "android-14\lib\d8.jar"
$zipalign = Join-Path $btDir "android-14\zipalign.exe"
$apksignerJar = Join-Path $btDir "android-14\lib\apksigner.jar"
$androidJar = Join-Path $plDir "android-34-ext7\android.jar"

function Find-FileRecursive([string]$dir, [string]$name) {
    if (!(Test-Path $dir)) { return $null }
    $f = Get-ChildItem -Path $dir -Filter $name -Recurse -File -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($f) { return $f.FullName }
    return $null
}

$aapt2 = Find-FileRecursive $btDir "aapt2.exe"
$d8Jar = Find-FileRecursive $btDir "d8.jar"
$zipalign = Find-FileRecursive $btDir "zipalign.exe"
$apksignerJar = Find-FileRecursive $btDir "apksigner.jar"
$androidJar = Find-FileRecursive $plDir "android.jar"

if (!$aapt2 -or !$d8Jar -or !$zipalign -or !$apksignerJar) {
    Write-Host "[Android 1/4] Downloading Google Android Build-Tools 35..." -ForegroundColor Cyan
    $btZip = Join-Path $toolchainDir "build-tools_r35_windows.zip"
    if (!(Test-Path $btZip) -or (Get-Item $btZip).Length -lt 1000000) {
        $wc = New-Object System.Net.WebClient
        $wc.DownloadFile("https://dl.google.com/android/repository/build-tools_r35_windows.zip", $btZip)
    }
    if (Test-Path $btDir) { Remove-Item $btDir -Recurse -Force }
    [System.IO.Compression.ZipFile]::ExtractToDirectory($btZip, $btDir)
    Remove-Item $btZip -Force -ErrorAction SilentlyContinue
    $aapt2 = Find-FileRecursive $btDir "aapt2.exe"
    $d8Jar = Find-FileRecursive $btDir "d8.jar"
    $zipalign = Find-FileRecursive $btDir "zipalign.exe"
    $apksignerJar = Find-FileRecursive $btDir "apksigner.jar"
    if (!$aapt2 -or !$d8Jar -or !$zipalign -or !$apksignerJar) { throw "Build-tools extraction incomplete." }
}

if (!$androidJar) {
    Write-Host "[Android 1/4] Downloading Google Android API 34 Platform (android.jar)..." -ForegroundColor Cyan
    $plZip = Join-Path $toolchainDir "platform-34-ext7_r02.zip"
    if (!(Test-Path $plZip) -or (Get-Item $plZip).Length -lt 1000000) {
        $wc = New-Object System.Net.WebClient
        $wc.DownloadFile("https://dl.google.com/android/repository/platform-34-ext7_r02.zip", $plZip)
    }
    New-Item -ItemType Directory -Force $plDir | Out-Null
    $targetJar = Join-Path $plDir "android.jar"
    $za = [System.IO.Compression.ZipFile]::OpenRead($plZip)
    try {
        $entry = $za.Entries | Where-Object { $_.Name -eq "android.jar" } | Select-Object -First 1
        if (!$entry) { throw "android.jar not found in platform archive." }
        [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $targetJar, $true)
    }
    finally {
        $za.Dispose()
    }
    Remove-Item $plZip -Force -ErrorAction SilentlyContinue
    $androidJar = $targetJar
}

Write-Host "  Toolchain ready: aapt2, d8, zipalign, apksigner, android-34" -ForegroundColor DarkGray

function Build-PureJavaApk {
    param(
        [string]$ProjectDir,
        [string]$OutApkPath,
        [string]$WorkDir,
        [string]$ManifestPath,
        [string]$AssetsDir,
        [string]$OverrideVersionName = "",
        [int]$OverrideVersionCode = 0
    )
    if (Test-Path $WorkDir) { Remove-Item $WorkDir -Recurse -Force }
    $classesDir = Join-Path $WorkDir "classes"
    $dexDir = Join-Path $WorkDir "dex"
    $resFlatZip = Join-Path $WorkDir "res.zip"
    $unalignedApk = Join-Path $WorkDir "unaligned.apk"
    New-Item -ItemType Directory -Force $classesDir, $dexDir | Out-Null

    # 1. Compile resources with aapt2
    $resDir = Join-Path $ProjectDir "res"
    & $aapt2 compile --dir $resDir -o $resFlatZip
    if ($LASTEXITCODE -ne 0) { throw "aapt2 compile failed for $ProjectDir" }

    # 2. Link resources + manifest with aapt2 (NOTE: do NOT pass -A on Windows because aapt2.exe writes '\' separators into asset ZIP paths, breaking Android AssetManager!)
    $linkArgs = @(
        "link",
        "-I", $androidJar,
        "--manifest", $ManifestPath,
        "--min-sdk-version", "24",
        "--target-sdk-version", "34",
        "--auto-add-overlay",
        "-o", $unalignedApk,
        $resFlatZip
    )
    if ($OverrideVersionName) {
        $linkArgs += @("--version-name", $OverrideVersionName)
    }
    if ($OverrideVersionCode -gt 0) {
        $linkArgs += @("--version-code", "$OverrideVersionCode")
    }
    & $aapt2 @linkArgs
    if ($LASTEXITCODE -ne 0) { throw "aapt2 link failed for $ProjectDir" }

    # 3. Compile Java sources (--release 8 for Android API 24+ compatibility)
    $srcDir = Join-Path $ProjectDir "src"
    $javaFiles = Get-ChildItem -Path $srcDir -Filter "*.java" -Recurse | ForEach-Object { $_.FullName }
    if ($javaFiles.Count -eq 0) { throw "No Java files in $srcDir" }

    & javac --release 8 -Xlint:-options -encoding UTF-8 -cp $androidJar -d $classesDir $javaFiles
    if ($LASTEXITCODE -ne 0) { throw "javac failed for $ProjectDir" }

    # 4. Convert .class -> classes.dex via d8
    $classFiles = Get-ChildItem -Path $classesDir -Filter "*.class" -Recurse | ForEach-Object { $_.FullName }
    & java -cp $d8Jar com.android.tools.r8.D8 --release --min-api 24 --lib $androidJar --output $dexDir $classFiles
    if ($LASTEXITCODE -ne 0) { throw "d8 failed for $ProjectDir" }

    # 5. Add classes.dex and all assets/* with strictly POSIX forward slashes '/'!
    $dexPath = Join-Path $dexDir "classes.dex"
    $zip = [System.IO.Compression.ZipFile]::Open($unalignedApk, [System.IO.Compression.ZipArchiveMode]::Update)
    try {
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $dexPath, "classes.dex", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
        if ($AssetsDir -and (Test-Path $AssetsDir)) {
            $assetsFull = (Resolve-Path $AssetsDir).Path.TrimEnd('\', '/')
            $assetFiles = Get-ChildItem -Path $assetsFull -File -Recurse | Sort-Object FullName
            foreach ($af in $assetFiles) {
                $rel = $af.FullName.Substring($assetsFull.Length).TrimStart('\', '/').Replace('\', '/')
                $entryName = "assets/$rel"
                $level = if ($rel -match '\.(apk|png|jpg|jpeg|webp|mp3|ogg|mp4)$') {
                    [System.IO.Compression.CompressionLevel]::NoCompression
                } else {
                    [System.IO.Compression.CompressionLevel]::Optimal
                }
                [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $af.FullName, $entryName, $level) | Out-Null
            }
        }
    }
    finally {
        $zip.Dispose()
    }

    # Verify ZERO backslashes exist in any ZIP entry name (prevents Android AssetManager FileNotFoundException!)
    $verifyZip = [System.IO.Compression.ZipFile]::OpenRead($unalignedApk)
    try {
        $badPaths = $verifyZip.Entries | Where-Object { $_.FullName.Contains('\') }
        if ($badPaths) {
            throw "Backslash detected in APK entries: $(($badPaths | Select-Object -ExpandProperty FullName) -join ', ')"
        }
    }
    finally {
        $verifyZip.Dispose()
    }

    # 6. Align APK on 4-byte boundary (required by Android 11+ for resources.arsc!)
    if (Test-Path $OutApkPath) { Remove-Item $OutApkPath -Force }
    & $zipalign -f -p 4 $unalignedApk $OutApkPath
    if ($LASTEXITCODE -ne 0) { throw "zipalign failed for $OutApkPath" }
}

# 2. Build template-runtime.apk
Write-Host "[Android 2/4] Compiling template-runtime.apk..." -ForegroundColor Cyan
$runtimeDir = Join-Path $root "android\runtime"
$templateApk = Join-Path $buildDir "template-runtime.apk"
Build-PureJavaApk `
    -ProjectDir $runtimeDir `
    -OutApkPath $templateApk `
    -WorkDir (Join-Path $androidBuildDir "runtime-work") `
    -ManifestPath (Join-Path $runtimeDir "AndroidManifest.xml") `
    -AssetsDir (Join-Path $runtimeDir "assets")

$tplSize = (Get-Item $templateApk).Length
Write-Host "  -> build\template-runtime.apk: $tplSize bytes" -ForegroundColor Green

# Verify template-runtime.apk with aapt2 dump badging
$badging = & $aapt2 dump badging $templateApk 2>&1 | Out-String
if ($LASTEXITCODE -ne 0) { throw "aapt2 dump badging failed on template-runtime.apk: $badging" }
Write-Host "  -> Verified template-runtime.apk with aapt2 dump badging." -ForegroundColor DarkGray

if ($RuntimeOnly) {
    Write-Host "RUNTIME TEMPLATE BUILD COMPLETE." -ForegroundColor Green
    exit 0
}

# 3. Build ApkForge.apk (Android mobile app embedding template-runtime.apk)
$studioDir = Join-Path $root "android\studio"
if (Test-Path (Join-Path $studioDir "AndroidManifest.xml")) {
    # Runtime JS execution smoke-test on studio/index.html (catches TDZ ReferenceError & missing DOM IDs before packaging!)
    if (Get-Command node -ErrorAction SilentlyContinue) {
        $studioHtmlPath = (Join-Path $studioDir "assets\studio\index.html") -replace '\\', '/'
        $smokeJs = @'
const fs = require('fs'), vm = require('vm');
const html = fs.readFileSync(process.argv[1], 'utf8');
const ids = new Set([...html.matchAll(/\bid\s*=\s*"([^"]+)"/g)].map(m => m[1]));
const code = [...html.matchAll(/<script[^>]*>([\s\S]*?)<\/script>/gi)].map(m => m[1]).join('\n');
for (const m of code.matchAll(/\$\(\s*['"]([^'"]+)['"]\s*\)/g)) {
  if (!ids.has(m[1])) throw new Error('Missing DOM id in studio/index.html: ' + m[1]);
}
const mk = (id, ds) => ({ id: id||'', textContent:'', innerHTML:'', value:'', src:'', checked:false, disabled:false, style:{}, dataset:ds||{}, className:'',
  classList:{ add(){}, remove(){}, toggle(){}, contains(){ return false; } }, setAttribute(){}, getAttribute(){ return null; },
  appendChild(c){ return c; }, querySelector(){ return mk(); }, querySelectorAll(){ return []; }, addEventListener(){}, focus(){}, onclick:null, onchange:null });
const map = {}; for (const id of ids) map[id] = mk(id);
const doc = { documentElement: mk('html'), getElementById(id){ if(!map[id]) throw new Error('Missing id: '+id); return map[id]; }, createElement(){ return mk(); }, querySelectorAll(){ return []; } };
const ns = new Proxy({}, { get: (_, p) => {
  if (p === 'getAppInfo') return () => '{"version":"1.2","settings":{"lang":"ru","theme":"dark","soundEnabled":true,"telemetryEnabled":false,"telemetryPromptShown":false}}';
  if (p === 'listProjects') return () => '[{"id":"p1","appName":"A","packageId":"com.a.b","versionName":"1.0","versionCode":1,"mode":"local","builds":[]}]';
  if (p === 'listWwwFiles') return () => '[{"path":"index.html","size":10}]';
  if (p === 'readWwwFile') return () => '<html/>';
  return () => '{"ok":true}';
}});
const sb = { document:doc, window:{}, NativeStudio:ns, console, Date, Math, JSON, String, Number, Array, Object, Boolean, RegExp, Error, setTimeout(){ return 1; }, clearTimeout(){} };
sb.window = sb;
vm.runInNewContext(code, sb, { filename: 'studio/index.html' });
'@
        $smokeTmp = [System.IO.Path]::GetTempFileName()
        try {
            [System.IO.File]::WriteAllText($smokeTmp, $smokeJs, (New-Object System.Text.UTF8Encoding($false)))
            & node $smokeTmp $studioHtmlPath
            if ($LASTEXITCODE -ne 0) { throw "studio/index.html runtime JS smoke test FAILED!" }
            Write-Host "  -> Verified studio/index.html JS runtime execution (0 TDZ/DOM errors)." -ForegroundColor DarkGray
        } finally {
            Remove-Item $smokeTmp -Force -ErrorAction SilentlyContinue
        }
    }

    Write-Host "[Android 3/4] Compiling ApkForge.apk v$Version (code $VersionCode)..." -ForegroundColor Cyan
    # Stage studio assets + copy template-runtime.apk & version.json into staged assets
    $stagedAssets = Join-Path $androidBuildDir "studio-assets"
    if (Test-Path $stagedAssets) { Remove-Item $stagedAssets -Recurse -Force }
    Copy-Item -Path (Join-Path $studioDir "assets") -Destination $stagedAssets -Recurse -Force
    Copy-Item -Path $templateApk -Destination (Join-Path $stagedAssets "template-runtime.apk") -Force
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText((Join-Path $stagedAssets "app_version.json"), "{`"version`":`"$Version`",`"versionCode`":$VersionCode}", $utf8NoBom)

    $unsignedStudioApk = Join-Path $androidBuildDir "ApkForge-unsigned.apk"
    Build-PureJavaApk `
        -ProjectDir $studioDir `
        -OutApkPath $unsignedStudioApk `
        -WorkDir (Join-Path $androidBuildDir "studio-work") `
        -ManifestPath (Join-Path $studioDir "AndroidManifest.xml") `
        -AssetsDir $stagedAssets `
        -OverrideVersionName $Version `
        -OverrideVersionCode $VersionCode

    # Persistent release keystore for ApkForge.apk (stored outside git so updates stay compatible)
    $ksPath = Join-Path $toolchainDir "apkforge-studio-release.p12"
    $ksPass = "ApkForgeMaster202p!"
    if (!(Test-Path $ksPath)) {
        Write-Host "  Generating persistent release keystore for ApkForge.apk..." -ForegroundColor DarkGray
        $prevEap = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        & keytool -genkeypair -keystore $ksPath -storetype PKCS12 -alias apkforge `
            -keyalg RSA -keysize 2048 -validity 10950 `
            -storepass $ksPass -keypass $ksPass `
            -dname "CN=ApkForge, OU=Master202p, O=Master202p, C=RU" 2>&1 | Out-Null
        $ktExit = $LASTEXITCODE
        $ErrorActionPreference = $prevEap
        if ($ktExit -ne 0) { throw "keytool failed to create studio keystore." }
    }

    $finalStudioApk = Join-Path $distDir "ApkForge.apk"
    if (Test-Path $finalStudioApk) { Remove-Item $finalStudioApk -Force }
    & java -jar $apksignerJar sign --ks $ksPath --ks-type PKCS12 --ks-pass "pass:$ksPass" --ks-key-alias apkforge `
        --v1-signing-enabled true --v2-signing-enabled true --v3-signing-enabled true `
        --out $finalStudioApk $unsignedStudioApk
    if ($LASTEXITCODE -ne 0) { throw "apksigner sign failed for ApkForge.apk" }

    Write-Host "[Android 4/4] Verifying ApkForge.apk with Google apksigner & aapt2..." -ForegroundColor Cyan
    $verifyOut = & java -jar $apksignerJar verify --verbose --print-certs $finalStudioApk 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { throw "apksigner verify failed: $verifyOut" }
    $studioBadging = & $aapt2 dump badging $finalStudioApk 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { throw "aapt2 dump badging failed on ApkForge.apk: $studioBadging" }

    $apkSize = (Get-Item $finalStudioApk).Length
    $apkSha = (Get-FileHash -Path $finalStudioApk -Algorithm SHA256).Hash.ToLowerInvariant()
    Write-Host "  -> dist\ApkForge.apk: $apkSize bytes | SHA-256: $apkSha" -ForegroundColor Green
    Write-Host "  -> Verified v1/v2/v3 signatures with official apksigner!" -ForegroundColor Green
}
