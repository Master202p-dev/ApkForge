# ApkForge Changelog

Versioning strictly follows `X.Y` from the single root `VERSION` file (`1.0 → 1.1 … 1.9 → 2.0`).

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
