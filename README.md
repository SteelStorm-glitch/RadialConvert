# RadialConvert

[![GitHub Releases](https://img.shields.io/badge/GitHub%20Releases-Скачать%20.exe-0078D4?style=for-the-badge&logo=github)](https://github.com/SteelStorm-glitch/RadialConvert/releases/latest)
[![Latest Release](https://img.shields.io/github/v/release/SteelStorm-glitch/RadialConvert?style=for-the-badge&label=Версия&color=0A84FF)](https://github.com/SteelStorm-glitch/RadialConvert/releases/latest)

**RadialConvert** — это быстрый радиальный конвертер файлов для **Windows 11**, встроенный прямо в контекстное меню Проводника.  
Нажмите правой кнопкой мыши по одному или нескольким файлам → выберите **RadialConvert**, чтобы открыть круговое меню с доступными форматами конвертации.

---

## Как это работает

1. **Контекстное меню Windows 11 (`RadialConvert.ShellExtension`)** — нативная DLL (`IExplorerCommand`), которая добавляет пункт **RadialConvert** в контекстное меню Проводника.
2. **Фоновый оверлей в трее (`RadialConvert.Overlay`)** — запускается автоматически при старте Windows (`HKCU\...\Run\RadialConvert`), принимает выбранные файлы через Named Pipe IPC, мгновенно показывает радиальное меню под курсором и уведомляет о результате конвертации.
3. **Настройки и оформление (`RadialConvert.Settings`)** — отдельное окно настроек: выбор готовых тем оформления (Liquid Glass, полупрозрачные, матовые, сезонные и др.), геометрия и анимация радиального меню, автозапуск и проверка обновлений через GitHub Releases.
4. **Установщик (`RadialConvert.Setup`)** — автономный установщик, который распаковывает приложение, регистрирует расширение Проводника и включает автозапуск.

---

## Поддерживаемые конвертации

| Категория | Форматы | Инструменты / примечания |
|---|---|---|
| **Изображения** | `.png`, `.jpg`, `.jpeg`, `.webp`, `.bmp`, `.ico` | Встроенный конвертер + склейка изображений в `.pdf` |
| **Документы и текст** | `.pdf`, `.docx`, `.doc`, `.rtf`, `.txt`, `.md`, `.html`, `.htm` | Инструменты PDF (`.pdf` → `.png` / `.jpg` / `.txt`), Word COM (при наличии Microsoft Word), Markdown/HTML ↔ DOCX/TXT |
| **Видео, аудио и GIF** | `.mp4`, `.mkv`, `.mov`, `.avi`, `.webm`, `.gif`, `.mp3`, `.wav`, `.flac`, `.m4a`, `.ogg` | Использует `ffmpeg` (из `PATH` или локально рядом с приложением) |
| **Архивы** | `.zip`, `.7z`, `.rar`, `.arc` | Создание и перепаковка архивов |

> Выходные файлы сохраняются рядом с исходным файлом с автоматическим разрешением конфликтов имён.

---

## Установка и запуск

### Готовые файлы
Скачать последнюю сборку можно на странице [**GitHub Releases**](https://github.com/SteelStorm-glitch/RadialConvert/releases/latest), либо взять собранные файлы локально из папки [`Apps/`](Apps):
- `RadialConvert.Setup.exe` — установщик (рекомендуется для установки и регистрации контекстного меню Windows 11)
- `RadialConvert.Overlay.exe` — фоновый процесс радиального меню в трее (`--tray` или `--files ...`)
- `RadialConvert.Settings.exe` — окно настроек

### Сборка из исходников
Требуется **.NET 10 SDK** и **Windows 10/11 SDK / MSVC** (для нативного `RadialConvertShell.dll`):

```powershell
# Сборка решения, тестов, ShellExtension, установщика и обновление папки Apps\
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1

# Запуск модульных тестов
dotnet test RadialConvert.sln -c Release
```

Дополнительные скрипты в [`scripts/`](scripts):
- `scripts/install.ps1` — локальная установка и регистрация автозапуска
- `scripts/uninstall.ps1` — удаление регистрации и автозапуска

---

## Структура проекта

```text
src/
├── RadialConvert.Core/            # Конвертеры, настройки, IPC (Named Pipes), автообновление и автозапуск
├── RadialConvert.UI/              # Общий контрол радиального меню, геометрия и темы
├── RadialConvert.Overlay/         # Фоновый трей-демон, окно оверлея и toast-уведомления
├── RadialConvert.Settings/        # Приложение настроек и кастомизации
├── RadialConvert.Setup/           # Автономный установщик (встраивает payload.zip)
├── RadialConvert.ShellExtension/  # Нативное расширение контекстного меню Проводника Windows 11 (C++)
└── RadialConvert.Package/         # Манифест и ассеты пакета
tests/
└── RadialConvert.Core.Tests/      # Модульные тесты (xUnit)
Apps/                              # Собранные однофайловые .exe
scripts/                           # Скрипты сборки, генерации ассетов и установки
```

---

## Автообновление

В настройках (вкладка **«Система»**) доступна кнопка **«Проверить обновления»**, которая проверяет новые релизы в репозитории [`SteelStorm-glitch/RadialConvert`](https://github.com/SteelStorm-glitch/RadialConvert) и при наличии новой версии скачивает и запускает `RadialConvert.Setup.exe` из последнего GitHub Release.
