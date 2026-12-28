# ApkForge

> **English version:** [README.en.md](README.en.md) · **Сайт и журнал обновлений:** [master202p-dev.github.io/ApkForge](https://master202p-dev.github.io/ApkForge/) · **История изменений:** [CHANGELOG.md](CHANGELOG.md)

**ApkForge** — безлимитный офлайн-конструктор **HTML в APK** для **Windows (`.exe`)** и **Android (`.apk`)** с сохранением проектов, управлением версиями и пересборкой обновлений поверх уже установленных приложений.

---

## Возможности

- **Безлимитно и 100% офлайн** — никаких подписок, квот, водяных знаков и серверов; сборка и подпись APK занимают меньше 0,1 секунды прямо на устройстве.
- **Сохранение проектов и пересборка обновлений** — каждый проект хранит свои файлы (`www/`), настройки, иконку, историю сборок и **постоянный ключ подписи RSA-2048**. При поднятии версии (`+0.1` или `+1.0`, автоинкремент `Version Code`) новый APK устанавливается на телефон **поверх старой версии без потери данных**.
- **Две нативные платформы** — полнофункциональная студия под **Windows (`ApkForgeSetup.exe` / `ApkForge.exe`)** и мобильное приложение под **Android (`ApkForge.apk`)** с установкой и отправкой собранного APK в одно касание.
- **Перенос проектов между ПК и телефоном** — экспорт и импорт `.apkforge.zip` переносит код, иконку, настройки и ключ подписи между Windows и Android.
- **Поддержка любых веб-проектов** — один `.html`, многофайловый проект (`HTML / CSS / JS / картинки / звуки / шрифты`), импорт папки или `.zip`, либо обёртка веб-сайта (URL) с офлайн-заглушкой.
- **Студия иконки и тонкая настройка APK** — загрузка PNG/JPG или генератор градиентной иконки (автоматически собираются все 5 плотностей `mipmap-mdpi .. xxxhdpi`), выбор ориентации, цветов статус-бара и навигации, заставки, полноэкранного режима и разрешений `AndroidManifest.xml`.
- **Настоящая подпись APK v1 + v2** — собранные APK проходят официальную проверку `apksigner verify` (JAR v1 + APK Signature Scheme v2, 4-байтовое выравнивание `resources.arsc`) и работают на Android 7–16+.
- **Нативный мост `window.ApkForge`** — ваши HTML-приложения могут вызывать `ApkForge.vibrate(ms)`, `ApkForge.showToast(msg)`, `ApkForge.shareText(title, text)`, `ApkForge.copyText(text)`, `ApkForge.getVersion()` и `ApkForge.setStatusBarColor(hex)`.

---

## Скачать

Актуальные релизы публикуются в [GitHub Releases](https://github.com/Master202p-dev/ApkForge/releases/latest):

| Платформа | Файл | Описание |
|---|---|---|
| **Windows 10 / 11** | `ApkForgeSetup.exe` | Умный установщик (без прав админа, проверка `SHA-256`, защита всех личных файлов, `RU / EN`) |
| **Windows (Portable)** | `ApkForge.exe` | Автономный исполняемый файл (~415 КБ) со встроенным Android runtime |
| **Android 7.0 – 16+** | `ApkForge.apk` | Полноценная мобильная студия для создания, обновления и установки APK прямо с телефона |

---

## Сборка из исходников

Требования: Windows 10/11 (встроенный `.NET Framework 4.x csc.exe`) и JDK 17/21 (`javac`, `java`, `keytool`). Скрипт `build-android.ps1` автоматически скачает минимальный набор Google `build-tools` и `android.jar` в `%LOCALAPPDATA%\ApkForgeToolchain`.

```powershell
# Полная сборка: иконки + template-runtime.apk + ApkForge.apk + ApkForge.exe + ApkForgeSetup.exe
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

# Запуск автотестов (сборка APK, проверка apksigner v1+v2, защита файлов установщика, SHA-256)
powershell -NoProfile -ExecutionPolicy Bypass -File .\test-updater.ps1

# Повышение версии в VERSION (строго X.Y: 1.0 -> 1.1, после 1.9 -> 2.0)
powershell -NoProfile -ExecutionPolicy Bypass -File .\bump-version.ps1 -Type minor
```

---

## Конфиденциальность и анонимная диагностика

По умолчанию отправка диагностики **выключена (Opt-In)**. При первом запуске (или при установке) приложение один раз честно спрашивает согласие с предпросмотром реального JSON — переключить статус можно в любой момент в Настройках (при выключении локальные `action-log.jsonl` и `pending-*.json` сразу удаляются, а случайный `install_id` сбрасывается).

- **Отправляется только:** версия приложения (`X.Y`), версия ОС, архитектура, язык, версия движка предпросмотра (`WebView2`), активная вкладка и режим (`local`/`url`), счётчики файлов/проектов/сборок, флаги прав APK, тип ошибки, очищенный стек и обезличенная хронология действий (также доступна ручная отправка по команде `/sendlogs` или `ApkForge.exe --send-logs`).
- **Никогда не отправляется:** названия и код проектов, имена и содержимое файлов, `Package ID`, ссылки/URL, полные пути с именем пользователя, IP-адрес, HWID, имя ПК, email или буфер обмена.
- Код очистки и отправки полностью открыт в `src/TelemetryScrubber.cs`, `src/TelemetryClient.cs` и `android/studio/src/com/apkforge/studio/TelemetryClient.java`.

---

## Лицензия

[MIT License](LICENSE) — © 2026 Master202p.
