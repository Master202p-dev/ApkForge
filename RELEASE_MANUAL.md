# Руководство по сборке и релизу ApkForge

Этот документ описывает воспроизводимый процесс сборки, проверки и публикации релизов **ApkForge** (`Master202p-dev/ApkForge`) для **Windows (`.exe`)** и **Android (`.apk`)**.

## 1. Обновление версии (`X.Y`)

Единственный источник истины — файл `VERSION` в корне репозитория (строго формат `X.Y`, например `1.0`, `1.1`, `2.0`).

```powershell
# Малое обновление (+0.1, после 1.9 автоматически -> 2.0)
powershell -NoProfile -ExecutionPolicy Bypass -File .\bump-version.ps1 -Type minor

# Крупное обновление (+1.0, сброс Y в 0)
powershell -NoProfile -ExecutionPolicy Bypass -File .\bump-version.ps1 -Type major
```

После обновления `VERSION` добавьте запись сверху в `docs/changelog.json` (`"latest": true`, у предыдущей `"latest": false`), `CHANGELOG.md` и `CHANGELOG.en.md`.

## 2. Полная сборка и автотесты

```powershell
# 1. Сборка иконок, template-runtime.apk, ApkForge.apk, ApkForge.exe, ApkForgeSetup.exe и docs/manifest.json
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

# 2. Автопроверка: C# сборка APK, верификация v1+v2 через Google apksigner и aapt2, тесты установщика и SHA-256
powershell -NoProfile -ExecutionPolicy Bypass -File .\test-updater.ps1
```

## 3. Аудит перед публикацией

Перед каждым коммитом убедитесь, что в публичных файлах `0` упоминаний сторонних ОС/брендов и `0` утечек локальных путей или личной почты:

```powershell
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$files = Get-ChildItem -Recurse -File | Where-Object {
  $_.FullName -notmatch '\\(backup|\.git|dist|android\\build)\\' -and
  $_.Extension -in '.cs','.xaml','.java','.xml','.html','.json','.md','.ps1'
}
Select-String -Path $files.FullName -Pattern 'gmail\.com|C:\\Users\\(?!User\\)' -CaseSensitive:$false
```

## 4. Публикация в GitHub + Pages + Releases

В ветку `main` попадают **только чистые исходники и `docs/`** (без `.exe`, `.apk`, `.zip`, `backup/`). Бинарники (`ApkForgeSetup.exe`, `ApkForge.exe`, `ApkForge.apk`) и `docs/manifest.json` загружаются исключительно в **GitHub Releases** под тегом `vX.Y`.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\release.ps1
```

После публикации обязательно проверить вживую:
1. Сайт `https://master202p-dev.github.io/ApkForge/` отвечает `HTTP 200` без ошибок консоли и `404`.
2. `manifest.json` возвращает актуальную версию `X.Y`.
3. `ApkForgeSetup.exe`, `ApkForge.exe` и `ApkForge.apk` скачиваются с CDN, а их `SHA-256` 1-в-1 совпадает с `docs/manifest.json`.

## Журнал релизов

| Версия | Дата | Платформы | Статус проверки |
|---|---|---|---|
| `1.0` | 2026-12-28 | Windows (`ApkForgeSetup.exe`, `ApkForge.exe`) + Android (`ApkForge.apk`) | Опубликовано в `Master202p-dev/ApkForge` + GitHub Pages + Release `v1.0`; проверено `apksigner v1+v2`, `test-updater.ps1` 6/6, Opt-In телеметрия (`HTTP 200`), 0 секретов и 0 запрещённых брендов |
