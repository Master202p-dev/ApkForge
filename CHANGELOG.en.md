# ApkForge Changelog

Versioning strictly follows `X.Y` from the single root `VERSION` file (`1.0 → 1.1 … 1.9 → 2.0`).

## v1.2 — 2026-12-28

### Fixed
- **Android (`ApkForge.apk`):** fixed a critical JS initialization ordering bug (`ReferenceError` accessing `$` before declaration) that caused `v1.1` on Android to render empty with unresponsive buttons.
- Added a `window.onerror` diagnostic safeguard inside the Android mobile studio UI.

### Improved
- Embedded an automated Node.js runtime DOM smoke-test directly inside `build-android.ps1` (`vm.runInNewContext` validating all DOM IDs and script execution in `studio/index.html`) to catch runtime initialization errors before packaging any APK.

## v1.1 — 2026-12-28

### New
- **"Selected Project for APK Conversion"** hero panel on the Build tab (Windows & Android): clear visual `Project (HTML) → Output APK` flow strip, custom glass project selector (`GlassComboBox`), and one-click **"Pick HTML File → to APK"** / **"Pick Site Folder → to APK"** buttons (HTML & ZIP on Android).
- Live **Chromium preview (Edge WebView2)** on Windows with mobile touch emulation and `window.ApkForge` JS bridge, plus native fullscreen website preview overlay on Android.
- Whisper-quiet procedural **UI feedback sounds** (Windows in-memory WAV synth + Android Web Audio API) with Settings toggle and test button.
- Honest **first-launch Opt-In dialog** (disabled by default) on both Windows and Android, rich anonymous action-log breadcrumbs with double PII scrubbing, and `/sendlogs` (plus `ApkForge.exe --send-logs`) quick command.

### Fixed
- **Android "Not Found" on launch:** switched APK asset packaging to strict POSIX `/` paths, added Android 7.0+ (API 24+) Base64 signing compatibility, fixed compiled `-v4` launcher icon replacement, and added Android 8+ install-unknown-apps permission prompt.
- **Delete buttons (Windows & Android):** added quick `✕` delete controls on project cards, replaced WebView `confirm()`/`prompt()` with native glass modals on Android, updated **Delete File** to remove files cleanly or offer clearing `index.html`, and ensured deleting the last project creates a clean `New Project` instead of respawning the deleted one.
- **Windows startup flow:** closed the `Funnel Warp` 3D overlay cleanly before displaying the first-launch consent dialog; `ApkForgeSetup.exe` now registers the install folder in the user `PATH`.

### Improved
- Upgraded visuals & animations: ambient emerald backdrop glow, custom dark/light `GlassComboBox`, crisp vector SVG tab icons, 5 animated build pipeline stage chips (`AXML → 5× Icons → HTML → ZIP Align → RSA v1+v2`), and smooth `ReduceMotion`-aware tab and toast transitions.

## v1.0 — 2026-12-28

### New
- Released two native platforms: Windows desktop studio `ApkForge.exe` + smart installer `ApkForgeSetup.exe`, and Android mobile app `ApkForge.apk`.
- Unlimited offline project library automatically persisting `www/` files, APK config, app icon, and build history.
- Dedicated persistent `RSA-2048` signing key per project plus one-click version bumping (`+0.1` with `1.9 → 2.0` rollover, `+1.0`, auto-incrementing `Version Code`) so rebuilt APKs install seamlessly over older builds without losing app data.
- Built-in offline APK compiler: binary `AndroidManifest.xml` (AXML) patcher with full Unicode & dynamic permissions, 5-density `mipmap` icon generator, 4-byte aligned `resources.arsc`, and `APK Signature Scheme v1 + v2` signing.
- Icon Studio, 6 HTML5 starter templates, file/folder/ZIP import, URL wrapper mode with offline fallback, native `window.ApkForge` JS bridge, live mobile preview, and cross-platform `.apkforge.zip` project exchange.
- Strict Opt-In (disabled by default) anonymous diagnostics and crash reporting with double PII scrubbing and live JSON preview.

### Improved
- Zero-lag `1:1` native window dragging (`DragMove`), `380 ms` GPU `Funnel Warp` open/minimize/restore transitions, right-aligned `28×28 px` vector `Glass Circles`, and 5-phase spring buttons with `Pointer Spotlight`.
- Bilingual `RU / EN` interface in main app Settings (with OS locale auto-detection) and in-place `28 px` concentric glass switcher in the installer header.
