# RadialConvert — Design Specification

## 1. Architecture
RadialConvert is a Windows 11 native radial context-menu file converter built on `.NET 10` (C# / WPF) and a lightweight native x64 Win32 C++ COM Shell Extension (`IExplorerCommand`).

Components:
1. **`RadialConvert.Core`** (`net10.0-windows`): Settings persistence & hot-reload watcher (`%APPDATA%\RadialConvert\settings.json`), Named Pipe IPC (`RadialConvert_IPC_v1`), output path conflict resolution, rolling logger, adaptive radial menu builder, and modular `IConverter` engine (Images, Image→PDF, PDF tools, Markup/Text, Microsoft Word COM automation).
2. **`RadialConvert.UI`** (`net10.0-windows`, WPF): Shared reusable `RadialMenuControl`, polar geometry builder/hit-tester, theme palette generator, and cursor-emergence/fan animations. Used identically by the live Overlay and Settings Live Preview.
3. **`RadialConvert.Overlay`** (`RadialConvert.Overlay.exe`): Single-instance tray host (`--tray` / `--files`), Named Pipe server, DPI-aware transparent topmost `RadialOverlayWindow`, and non-activating `ToastNotificationWindow` with Explorer reveal.
4. **`RadialConvert.Settings`** (`RadialConvert.Settings.exe`): Standalone customization app with 4 settings tabs (Внешний вид, Поведение, Конвертация, Система) and live interactive radial preview.
5. **`RadialConvert.ShellExtension`** (`RadialConvert.ShellExtension.dll`): Native x64 COM `IExplorerCommand` DLL packaged via Sparse MSIX (`RadialConvert.Package/AppxManifest.xml`) so `"Конвертировать..."` appears directly in the primary Windows 11 right-click menu.

## 2. Adaptive Radial Menu & Formats (v1)
- **Center Hub**: Displays file type / count badge or hovered action title; click/Esc/outside-click closes.
- **Inner Ring**: Adaptive categories based on selected file extension(s).
- **Outer Fan**: Expands radially outward directly above the active parent sector (by hover or click).
- **Animations**: Emergence from cursor center (`Scale` 0.30→1.0 + `Opacity` 0→1, `CubicEase Out`), fan slide/scale expansion, smooth contraction on close.
- **Supported Conversions**:
  - **PDF**: `Документ` (`DOCX`, `RTF`), `Картинки` (`PNG`, `JPG`), `Текст` (`TXT`), `Инструменты` (`Сжать PDF`, `Объединить PDF` when 2+ PDFs selected).
  - **DOCX / DOC / RTF**: `Документ` (`PDF`, `DOCX`, `RTF`), `Веб и текст` (`HTML`, `Markdown`, `TXT`).
  - **MD / HTML / TXT**: `Документ` (`PDF`, `DOCX`), `Веб и текст` (`HTML`, `Markdown`, `TXT`).
  - **Images (`PNG`, `JPG`, `WEBP`, `BMP`, `TIFF`, `GIF`, `ICO`)**: `Формат` (`PNG`, `JPG`, `WEBP`, `BMP`, `ICO`), `Документ` (`В PDF` — single or multi-page), `Размер` (`75%`, `50%`, `1920px`, `1080px`), `Сжатие` (`JPG`, `WebP`).

## 3. Output, Settings & Reliability
- Outputs save next to the source file (`AutoSuffix` adds `(1)`, `(2)` or `Overwrite`). Multi-page PDF→Image exports save into `<name>_pages/` (or single file if 1 page).
- `WordComConverter` runs serialized on an STA thread with `DisplayAlerts = 0`, explicit PID tracking, timeout protection, and strict `finally` cleanup.
- Settings auto-save to `%APPDATA%\RadialConvert\settings.json` and hot-reload in `RadialConvert.Overlay.exe`.
