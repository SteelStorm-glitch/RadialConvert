using RadialConvert.Core.Settings;

namespace RadialConvert.Core.Conversion;

public static class ActionIds
{
    // Document outputs
    public const string ToDocx = "to-docx";
    public const string ToPdf = "to-pdf";
    public const string ToRtf = "to-rtf";
    public const string ToHtml = "to-html";
    public const string ToMarkdown = "to-md";
    public const string ToTxt = "to-txt";

    // PDF tools
    public const string PdfToPng = "pdf-to-png";
    public const string PdfToJpg = "pdf-to-jpg";
    public const string PdfCompress = "pdf-compress";
    public const string PdfMerge = "pdf-merge";

    // Image formats
    public const string ImgToPng = "img-to-png";
    public const string ImgToJpg = "img-to-jpg";
    public const string ImgToWebp = "img-to-webp";
    public const string ImgToBmp = "img-to-bmp";
    public const string ImgToIco = "img-to-ico";
    public const string ImgToPdf = "img-to-pdf";

    // Image resize
    public const string ImgResize75 = "img-resize-75";
    public const string ImgResize50 = "img-resize-50";
    public const string ImgResize1920 = "img-resize-1920";
    public const string ImgResize1080 = "img-resize-1080";

    // Image compress
    public const string ImgCompressJpg = "img-compress-jpg";
    public const string ImgCompressWebp = "img-compress-webp";

    // Video
    public const string VidToMp4 = "vid-to-mp4";
    public const string VidToMkv = "vid-to-mkv";
    public const string VidToWebm = "vid-to-webm";
    public const string VidToAvi = "vid-to-avi";
    public const string VidToMov = "vid-to-mov";
    public const string VidToGif = "vid-to-gif";
    public const string VidCompress = "vid-compress";

    // Audio
    public const string AudToMp3 = "aud-to-mp3";
    public const string AudToWav = "aud-to-wav";
    public const string AudToOgg = "aud-to-ogg";
    public const string AudToFlac = "aud-to-flac";
    public const string AudToM4a = "aud-to-m4a";

    // Archives
    public const string ArcExtract = "arc-extract";
    public const string ArcToZip = "arc-to-zip";
    public const string ArcTo7z = "arc-to-7z";
    public const string ArcToTarGz = "arc-to-targz";
}

/// <summary>
/// Builds an adaptive radial menu tailored to the selected file extensions and user settings.
/// </summary>
public static class RadialMenuBuilder
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tiff", ".tif", ".gif", ".ico"
    };

    private static readonly HashSet<string> WordExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".docx", ".doc", ".rtf"
    };

    private static readonly HashSet<string> MarkupTextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".markdown", ".html", ".htm", ".txt"
    };

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".avi", ".mov", ".webm", ".flv", ".wmv", ".m4v"
    };

    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".ogg", ".flac", ".m4a", ".aac", ".wma", ".opus"
    };

    private static readonly HashSet<string> ArchiveExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip", ".7z", ".rar", ".tar", ".tar.gz", ".tgz", ".tar.bz2", ".tar.xz", ".gz"
    };

    public static IReadOnlyList<RadialAction> GetAllConfigurableActions(AppSettings? settings = null)
    {
        var jpgQ = settings?.JpegQuality ?? 85;
        var webpQ = settings?.WebpQuality ?? 85;
        return
        [
            new(ActionIds.ToDocx, "Word (DOCX)", "DOCX", ".docx", "Преобразовать в документ Word", "doc"),
            new(ActionIds.ToPdf, "PDF", "PDF", ".pdf", "Сохранить как PDF-документ", "doc"),
            new(ActionIds.ToRtf, "RTF", "RTF", ".rtf", "Сохранить в формате RTF", "doc"),
            new(ActionIds.ToHtml, "HTML", "HTML", ".html", "Экспортировать в веб-страницу HTML", "web"),
            new(ActionIds.ToMarkdown, "Markdown", "MD", ".md", "Экспортировать в Markdown", "web"),
            new(ActionIds.ToTxt, "Текст (TXT)", "TXT", ".txt", "Извлечь обычный текст", "text"),
            new(ActionIds.PdfToPng, "PNG (страницы)", "PNG", ".png", "Рендер страниц PDF в PNG", "img"),
            new(ActionIds.PdfToJpg, "JPG (страницы)", "JPG", ".jpg", "Рендер страниц PDF в JPG", "img"),
            new(ActionIds.PdfCompress, "Сжать PDF", "Сжать", ".pdf", "Оптимизировать размер PDF", "tools"),
            new(ActionIds.PdfMerge, "Объединить PDF", "Склеить", ".pdf", "Объединить выбранные PDF в один", "tools", IsBatchAction: true),
            new(ActionIds.ImgToPng, "PNG", "PNG", ".png", "Конвертировать в PNG без потерь", "format"),
            new(ActionIds.ImgToJpg, "JPG", "JPG", ".jpg", "Конвертировать в JPG", "format"),
            new(ActionIds.ImgToWebp, "WebP", "WEBP", ".webp", "Конвертировать в WebP", "format"),
            new(ActionIds.ImgToBmp, "BMP", "BMP", ".bmp", "Конвертировать в BMP", "format"),
            new(ActionIds.ImgToIco, "ICO", "ICO", ".ico", "Создать значок Windows (.ico)", "format"),
            new(ActionIds.ImgToPdf, "В PDF", "PDF", ".pdf", "Собрать изображение в PDF", "doc", IsBatchAction: true),
            new(ActionIds.ImgResize75, "75%", "75%", "", "Уменьшить размер до 75%", "resize"),
            new(ActionIds.ImgResize50, "50%", "50%", "", "Уменьшить размер до 50%", "resize"),
            new(ActionIds.ImgResize1920, "1920px", "1920", "", "Вписать по длинной стороне 1920px", "resize"),
            new(ActionIds.ImgResize1080, "1080px", "1080", "", "Вписать по длинной стороне 1080px", "resize"),
            new(ActionIds.ImgCompressJpg, $"JPG {jpgQ}%", $"JPG {jpgQ}%", ".jpg", $"Сжать в JPG (качество {jpgQ}%)", "compress"),
            new(ActionIds.ImgCompressWebp, $"WebP {webpQ}%", $"WebP {webpQ}%", ".webp", $"Сжать в WebP (качество {webpQ}%)", "compress"),
            new(ActionIds.VidToMp4, "MP4", "MP4", ".mp4", "Конвертировать видео в MP4 (H.264)", "video"),
            new(ActionIds.VidToMkv, "MKV", "MKV", ".mkv", "Конвертировать видео в MKV", "video"),
            new(ActionIds.VidToWebm, "WebM", "WEBM", ".webm", "Конвертировать видео в WebM (VP9)", "video"),
            new(ActionIds.VidToAvi, "AVI", "AVI", ".avi", "Конвертировать видео в AVI", "video"),
            new(ActionIds.VidToMov, "MOV", "MOV", ".mov", "Конвертировать видео в MOV", "video"),
            new(ActionIds.VidToGif, "GIF", "GIF", ".gif", "Преобразовать видео в анимацию GIF", "video"),
            new(ActionIds.VidCompress, "Сжать MP4", "Сжать", ".mp4", "Сжать видео в MP4 без заметной потери качества", "compress"),
            new(ActionIds.AudToMp3, "MP3", "MP3", ".mp3", "Конвертировать / извлечь аудио в MP3", "audio"),
            new(ActionIds.AudToWav, "WAV", "WAV", ".wav", "Конвертировать / извлечь аудио в WAV", "audio"),
            new(ActionIds.AudToOgg, "OGG", "OGG", ".ogg", "Конвертировать / извлечь аудио в OGG", "audio"),
            new(ActionIds.AudToFlac, "FLAC", "FLAC", ".flac", "Конвертировать аудио в FLAC без потерь", "audio"),
            new(ActionIds.AudToM4a, "M4A (AAC)", "M4A", ".m4a", "Конвертировать аудио в M4A", "audio"),
            new(ActionIds.ArcExtract, "Распаковать", "В папку", "", "Распаковать архив в папку рядом", "extract"),
            new(ActionIds.ArcToZip, "В ZIP", "ZIP", ".zip", "Перепаковать архив в ZIP", "repack"),
            new(ActionIds.ArcTo7z, "В 7Z", "7Z", ".7z", "Перепаковать архив в 7Z", "repack"),
            new(ActionIds.ArcToTarGz, "В TAR.GZ", "TAR.GZ", ".tar.gz", "Перепаковать архив в TAR.GZ", "repack"),
        ];
    }

    public static RadialMenuModel Build(IReadOnlyList<string> filePaths, AppSettings settings)
    {
        var files = filePaths
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (files.Count == 0)
        {
            return new RadialMenuModel
            {
                CenterTitle = "Нет файлов",
                CenterSubtitle = "Закрыть",
                Files = files
            };
        }

        var disabled = new HashSet<string>(settings.DisabledActionIds ?? [], StringComparer.OrdinalIgnoreCase);

        if (files.Count == 1)
        {
            var ext = GetLogicalExtension(files[0]);
            var sections = FilterDisabled(BuildSectionsForExtension(ext, isMulti: false, settings), disabled);
            var extLabel = ext.TrimStart('.').ToUpperInvariant();
            if (string.IsNullOrEmpty(extLabel)) extLabel = "ФАЙЛ";

            return new RadialMenuModel
            {
                CenterTitle = extLabel,
                CenterSubtitle = sections.Count > 0 ? Path.GetFileName(files[0]) : "Формат не поддерживается",
                Sections = sections,
                Files = files
            };
        }

        // Multiple files: compute common sections across all files.
        var perFileSections = files
            .Select(f => FilterDisabled(BuildSectionsForExtension(GetLogicalExtension(f), isMulti: true, settings), disabled))
            .ToList();

        var commonActionIds = perFileSections
            .Select(list => list.SelectMany(s => s.Actions).Select(a => a.Id).ToHashSet(StringComparer.OrdinalIgnoreCase))
            .Aggregate((acc, next) =>
            {
                acc.IntersectWith(next);
                return acc;
            });

        var mergedSections = perFileSections[0]
            .Select(s => new RadialSection(
                s.Id,
                s.Title,
                s.IconGlyph,
                s.Actions.Where(a => commonActionIds.Contains(a.Id)).ToList()))
            .Where(s => s.Actions.Count > 0)
            .ToList();

        return new RadialMenuModel
        {
            CenterTitle = $"{files.Count} файла",
            CenterSubtitle = mergedSections.Count > 0 ? "Пакетная обработка" : "Разные или неподдерживаемые типы",
            Sections = mergedSections,
            Files = files
        };
    }

    private static List<RadialSection> BuildSectionsForExtension(string ext, bool isMulti, AppSettings settings)
    {
        if (ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            var toolsActions = new List<RadialAction>
            {
                new(ActionIds.PdfCompress, "Сжать PDF", "Сжать", ".pdf", "Уменьшить размер PDF", "tools")
            };
            if (isMulti)
            {
                toolsActions.Add(new(ActionIds.PdfMerge, "Объединить", "Склеить", ".pdf", "Склеить выбранные PDF в один файл", "tools", IsBatchAction: true));
            }

            return
            [
                new("doc", "Документ", "\uE8A5",
                [
                    new(ActionIds.ToDocx, "Word (DOCX)", "DOCX", ".docx", "Конвертировать PDF в Word", "doc"),
                    new(ActionIds.ToRtf, "RTF", "RTF", ".rtf", "Конвертировать PDF в RTF", "doc")
                ]),
                new("img", "Картинки", "\uE91B",
                [
                    new(ActionIds.PdfToPng, "PNG", "PNG", ".png", "Сохранить страницы как PNG", "img"),
                    new(ActionIds.PdfToJpg, "JPG", "JPG", ".jpg", "Сохранить страницы как JPG", "img")
                ]),
                new("text", "Текст", "\uE8D2",
                [
                    new(ActionIds.ToTxt, "TXT", "TXT", ".txt", "Извлечь текст из PDF", "text")
                ]),
                new("tools", "Инструменты", "\uE90F", toolsActions)
            ];
        }

        if (WordExtensions.Contains(ext))
        {
            var docActions = new List<RadialAction>
            {
                new(ActionIds.ToPdf, "PDF", "PDF", ".pdf", "Экспорт документа в PDF", "doc")
            };
            if (!ext.Equals(".docx", StringComparison.OrdinalIgnoreCase))
            {
                docActions.Add(new(ActionIds.ToDocx, "Word (DOCX)", "DOCX", ".docx", "Конвертировать в DOCX", "doc"));
            }
            if (!ext.Equals(".rtf", StringComparison.OrdinalIgnoreCase))
            {
                docActions.Add(new(ActionIds.ToRtf, "RTF", "RTF", ".rtf", "Конвертировать в RTF", "doc"));
            }

            return
            [
                new("doc", "Документ", "\uE8A5", docActions),
                new("web", "Веб и текст", "\uE8D2",
                [
                    new(ActionIds.ToHtml, "HTML", "HTML", ".html", "Экспортировать в HTML", "web"),
                    new(ActionIds.ToMarkdown, "Markdown", "MD", ".md", "Экспортировать в Markdown", "web"),
                    new(ActionIds.ToTxt, "TXT", "TXT", ".txt", "Извлечь чистый текст", "web")
                ])
            ];
        }

        if (MarkupTextExtensions.Contains(ext))
        {
            var webActions = new List<RadialAction>();
            if (!ext.Equals(".html", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".htm", StringComparison.OrdinalIgnoreCase))
            {
                webActions.Add(new(ActionIds.ToHtml, "HTML", "HTML", ".html", "Преобразовать в HTML", "web"));
            }
            if (!ext.Equals(".md", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".markdown", StringComparison.OrdinalIgnoreCase))
            {
                webActions.Add(new(ActionIds.ToMarkdown, "Markdown", "MD", ".md", "Преобразовать в Markdown", "web"));
            }
            if (!ext.Equals(".txt", StringComparison.OrdinalIgnoreCase))
            {
                webActions.Add(new(ActionIds.ToTxt, "TXT", "TXT", ".txt", "Преобразовать в обычный текст", "web"));
            }

            var sections = new List<RadialSection>
            {
                new("doc", "Документ", "\uE8A5",
                [
                    new(ActionIds.ToPdf, "PDF", "PDF", ".pdf", "Создать PDF-документ", "doc"),
                    new(ActionIds.ToDocx, "Word (DOCX)", "DOCX", ".docx", "Создать документ Word", "doc")
                ])
            };

            if (webActions.Count > 0)
            {
                sections.Add(new("web", "Веб и текст", "\uE8D2", webActions));
            }

            return sections;
        }

        if (ImageExtensions.Contains(ext))
        {
            var formatActions = new List<RadialAction>();
            if (!ext.Equals(".png", StringComparison.OrdinalIgnoreCase))
                formatActions.Add(new(ActionIds.ImgToPng, "PNG", "PNG", ".png", "Конвертировать в PNG", "format"));
            if (!ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase))
                formatActions.Add(new(ActionIds.ImgToJpg, "JPG", "JPG", ".jpg", "Конвертировать в JPG", "format"));
            if (!ext.Equals(".webp", StringComparison.OrdinalIgnoreCase))
                formatActions.Add(new(ActionIds.ImgToWebp, "WebP", "WEBP", ".webp", "Конвертировать в WebP", "format"));
            if (!ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase))
                formatActions.Add(new(ActionIds.ImgToBmp, "BMP", "BMP", ".bmp", "Конвертировать в BMP", "format"));
            if (!ext.Equals(".ico", StringComparison.OrdinalIgnoreCase))
                formatActions.Add(new(ActionIds.ImgToIco, "ICO", "ICO", ".ico", "Создать иконку ICO", "format"));

            var sections = new List<RadialSection>();
            if (formatActions.Count > 0)
            {
                sections.Add(new("format", "Формат", "\uE91B", formatActions));
            }

            sections.Add(new("doc", "В документ", "\uE8A5",
            [
                new(ActionIds.ImgToPdf, isMulti ? "Собрать PDF" : "В PDF", "PDF", ".pdf",
                    isMulti ? "Собрать все фото в один PDF" : "Сохранить изображение как PDF",
                    "doc", IsBatchAction: isMulti)
            ]));

            sections.Add(new("resize", "Размер", "\uE740",
            [
                new(ActionIds.ImgResize75, "75%", "75%", "", "Уменьшить до 75%", "resize"),
                new(ActionIds.ImgResize50, "50%", "50%", "", "Уменьшить до 50%", "resize"),
                new(ActionIds.ImgResize1920, "1920px", "1920", "", "Ограничить до 1920px", "resize"),
                new(ActionIds.ImgResize1080, "1080px", "1080", "", "Ограничить до 1080px", "resize")
            ]));

            sections.Add(new("compress", "Сжатие", "\uE7B8",
            [
                new(ActionIds.ImgCompressJpg, $"JPG {settings.JpegQuality}%", $"JPG {settings.JpegQuality}%", ".jpg",
                    $"Сжать в JPG ({settings.JpegQuality}%)", "compress"),
                new(ActionIds.ImgCompressWebp, $"WebP {settings.WebpQuality}%", $"WebP {settings.WebpQuality}%", ".webp",
                    $"Сжать в WebP ({settings.WebpQuality}%)", "compress")
            ]));

            return sections;
        }

        if (VideoExtensions.Contains(ext))
        {
            var videoActions = new List<RadialAction>();
            if (!ext.Equals(".mp4", StringComparison.OrdinalIgnoreCase))
                videoActions.Add(new(ActionIds.VidToMp4, "MP4", "MP4", ".mp4", "Конвертировать в MP4", "video"));
            if (!ext.Equals(".mkv", StringComparison.OrdinalIgnoreCase))
                videoActions.Add(new(ActionIds.VidToMkv, "MKV", "MKV", ".mkv", "Конвертировать в MKV", "video"));
            if (!ext.Equals(".webm", StringComparison.OrdinalIgnoreCase))
                videoActions.Add(new(ActionIds.VidToWebm, "WebM", "WEBM", ".webm", "Конвертировать в WebM", "video"));
            if (!ext.Equals(".avi", StringComparison.OrdinalIgnoreCase))
                videoActions.Add(new(ActionIds.VidToAvi, "AVI", "AVI", ".avi", "Конвертировать в AVI", "video"));
            if (!ext.Equals(".mov", StringComparison.OrdinalIgnoreCase))
                videoActions.Add(new(ActionIds.VidToMov, "MOV", "MOV", ".mov", "Конвертировать в MOV", "video"));
            videoActions.Add(new(ActionIds.VidToGif, "GIF", "GIF", ".gif", "Сделать анимацию GIF", "video"));

            return
            [
                new("video", "Видео", "\uE714", videoActions),
                new("audio", "Звук", "\uE8D6",
                [
                    new(ActionIds.AudToMp3, "MP3", "MP3", ".mp3", "Извлечь звук в MP3", "audio"),
                    new(ActionIds.AudToWav, "WAV", "WAV", ".wav", "Извлечь звук в WAV", "audio"),
                    new(ActionIds.AudToOgg, "OGG", "OGG", ".ogg", "Извлечь звук в OGG", "audio"),
                    new(ActionIds.AudToM4a, "M4A", "M4A", ".m4a", "Извлечь звук в M4A", "audio")
                ]),
                new("compress", "Сжатие", "\uE7B8",
                [
                    new(ActionIds.VidCompress, "Сжать MP4", "Сжать", ".mp4", "Уменьшить размер видео (H.264)", "compress")
                ])
            ];
        }

        if (AudioExtensions.Contains(ext))
        {
            var audioActions = new List<RadialAction>();
            if (!ext.Equals(".mp3", StringComparison.OrdinalIgnoreCase))
                audioActions.Add(new(ActionIds.AudToMp3, "MP3", "MP3", ".mp3", "Конвертировать в MP3", "audio"));
            if (!ext.Equals(".wav", StringComparison.OrdinalIgnoreCase))
                audioActions.Add(new(ActionIds.AudToWav, "WAV", "WAV", ".wav", "Конвертировать в WAV", "audio"));
            if (!ext.Equals(".ogg", StringComparison.OrdinalIgnoreCase))
                audioActions.Add(new(ActionIds.AudToOgg, "OGG", "OGG", ".ogg", "Конвертировать в OGG", "audio"));
            if (!ext.Equals(".flac", StringComparison.OrdinalIgnoreCase))
                audioActions.Add(new(ActionIds.AudToFlac, "FLAC", "FLAC", ".flac", "Конвертировать в FLAC без потерь", "audio"));
            if (!ext.Equals(".m4a", StringComparison.OrdinalIgnoreCase))
                audioActions.Add(new(ActionIds.AudToM4a, "M4A", "M4A", ".m4a", "Конвертировать в M4A (AAC)", "audio"));

            return
            [
                new("audio", "Аудио", "\uE8D6", audioActions)
            ];
        }

        if (ArchiveExtensions.Contains(ext))
        {
            var repackActions = new List<RadialAction>();
            if (!ext.Equals(".zip", StringComparison.OrdinalIgnoreCase))
                repackActions.Add(new(ActionIds.ArcToZip, "В ZIP", "ZIP", ".zip", "Перепаковать в ZIP", "repack"));
            if (!ext.Equals(".7z", StringComparison.OrdinalIgnoreCase))
                repackActions.Add(new(ActionIds.ArcTo7z, "В 7Z", "7Z", ".7z", "Перепаковать в 7Z", "repack"));
            if (!ext.Equals(".tar.gz", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".tgz", StringComparison.OrdinalIgnoreCase))
                repackActions.Add(new(ActionIds.ArcToTarGz, "В TAR.GZ", "TAR.GZ", ".tar.gz", "Перепаковать в TAR.GZ", "repack"));

            var sections = new List<RadialSection>
            {
                new("extract", "Распаковать", "\uE8DE",
                [
                    new(ActionIds.ArcExtract, "В папку", "В папку", "", "Распаковать содержимое рядом", "extract")
                ])
            };
            if (repackActions.Count > 0)
            {
                sections.Add(new("repack", "Перепаковать", "\uE7B8", repackActions));
            }
            return sections;
        }

        return [];
    }

    private static string GetLogicalExtension(string filePath)
    {
        var fileName = Path.GetFileName(filePath);
        if (fileName.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)) return ".tar.gz";
        if (fileName.EndsWith(".tar.bz2", StringComparison.OrdinalIgnoreCase)) return ".tar.bz2";
        if (fileName.EndsWith(".tar.xz", StringComparison.OrdinalIgnoreCase)) return ".tar.xz";
        return Path.GetExtension(filePath);
    }

    private static List<RadialSection> FilterDisabled(List<RadialSection> sections, HashSet<string> disabled)
    {
        if (disabled.Count == 0)
        {
            return sections;
        }

        return sections
            .Select(s => new RadialSection(
                s.Id,
                s.Title,
                s.IconGlyph,
                s.Actions.Where(a => !disabled.Contains(a.Id)).ToList()))
            .Where(s => s.Actions.Count > 0)
            .ToList();
    }
}
