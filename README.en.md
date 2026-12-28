# ApkForge

> **Русская версия:** [README.md](README.md) · **Website & Devlog:** [master202p-dev.github.io/ApkForge](https://master202p-dev.github.io/ApkForge/?lang=en) · **Changelog:** [CHANGELOG.en.md](CHANGELOG.en.md)

**ApkForge** is an unlimited, 100% offline **HTML-to-APK Builder** for **Windows (`.exe`)** and **Android (`.apk`)** with persistent saved projects, seamless version bumping, and in-place Android app updates.

---

## Highlights

- **Unlimited & 100% Offline** — zero accounts, quotas, watermarks, or cloud dependencies. Builds and signs complete APKs locally in under 100 ms.
- **Saved Projects & Seamless App Updates** — every project persists its web files (`www/`), config, icon, build history, and a **dedicated RSA-2048 signing key**. Bumping the version (`+0.1` / `+1.0`, auto-incrementing `Version Code`) generates a compatible APK that updates in place over previous installs without losing app data.
- **Two Native Platforms** — full desktop studio for **Windows (`ApkForgeSetup.exe` / `ApkForge.exe`)** and mobile studio for **Android (`ApkForge.apk`)** with one-tap APK install and share.
- **Cross-Platform Project Exchange** — `.apkforge.zip` archives transfer source files, icons, config, and signing keys seamlessly between Windows and Android.
- **Full Web Project Support** — single HTML file, multi-file web apps (`HTML / CSS / JS / media / fonts`), folder or ZIP import, or Website URL wrapper with bundled offline fallback.
- **Icon Studio & APK Configuration** — upload PNG/JPG or generate custom gradient icons (automatically exported to all 5 `mipmap` densities), customize orientation, status/navigation bar colors, splash screen, fullscreen mode, and binary `AndroidManifest.xml` permissions.
- **Genuine v1 + v2 APK Signing** — generated APKs pass official Google `apksigner verify` (JAR v1 + APK Signature Scheme v2, 4-byte aligned `resources.arsc`) for Android 7 through 16+.
- **Native `window.ApkForge` JS Bridge** — built apps can invoke `ApkForge.vibrate(ms)`, `ApkForge.showToast(msg)`, `ApkForge.shareText(title, text)`, `ApkForge.copyText(text)`, `ApkForge.getVersion()`, and `ApkForge.setStatusBarColor(hex)`.

---

## Download

Latest binaries are published in [GitHub Releases](https://github.com/Master202p-dev/ApkForge/releases/latest):

| Platform | File | Description |
|---|---|---|
| **Windows 10 / 11** | `ApkForgeSetup.exe` | Smart zero-UAC installer with `SHA-256` verification, fail-safe user file protection, and `RU / EN` |
| **Windows (Portable)** | `ApkForge.exe` | Self-contained native WPF executable (~415 KB) with embedded Android runtime |
| **Android 7.0 – 16+** | `ApkForge.apk` | Full mobile studio to edit, update versions, compile, and install APKs on your phone |

---

## Building from Source

Requirements: Windows 10/11 (built-in `.NET Framework 4.x csc.exe`) and JDK 17/21 (`javac`, `java`, `keytool`). `build-android.ps1` automatically fetches Google `build-tools` and `android.jar` into `%LOCALAPPDATA%\ApkForgeToolchain`.

```powershell
# Full build: icons + template-runtime.apk + ApkForge.apk + ApkForge.exe + ApkForgeSetup.exe
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

# Run full verification suite (APK build, apksigner v1+v2, installer safety scanner, SHA-256)
powershell -NoProfile -ExecutionPolicy Bypass -File .\test-updater.ps1

# Bump version in VERSION (strict X.Y format: 1.0 -> 1.1, 1.9 -> 2.0)
powershell -NoProfile -ExecutionPolicy Bypass -File .\bump-version.ps1 -Type minor
```

---

## Privacy & Anonymous Diagnostics

Diagnostics are **disabled by default (Opt-In)**. On first launch (or during setup), ApkForge asks once with a real JSON preview — and you can toggle it anytime in Settings (turning it off immediately wipes `action-log.jsonl` and `pending-*.json` and rotates the random `install_id`).

- **Only sent when enabled:** app version (`X.Y`), OS version, architecture, language, preview engine version (`WebView2`), active tab & mode (`local`/`url`), project/file/build counters, APK permission flags, exception type, scrubbed stack trace, and scrubbed anonymous action breadcrumbs (also sendable on demand via `/sendlogs` or `ApkForge.exe --send-logs`).
- **Never collected or sent:** project names or source code, filenames or contents, `Package ID`, URLs, full user paths, IP address, HWID, computer name, email, or clipboard contents.
- Full scrubbing and client code is open-source in `src/TelemetryScrubber.cs`, `src/TelemetryClient.cs`, and `android/studio/src/com/apkforge/studio/TelemetryClient.java`.

---

## License

[MIT License](LICENSE) — © 2026 Master202p.
