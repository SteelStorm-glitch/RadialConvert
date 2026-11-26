using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Markdig;
using RadialConvert.Core.Settings;
using RadialConvert.Core.Utilities;

namespace RadialConvert.Core.Conversion.Converters;

/// <summary>
/// Fast pure-C# conversions for Markdown, HTML, TXT, and OpenXML DOCX text/generation without launching Word.
/// </summary>
public sealed partial class MarkupTextConverter : IConverter
{
    private static readonly MarkdownPipeline MdPipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .Build();

    public bool CanHandle(string actionId, IReadOnlyList<string> files)
    {
        if (files.Count == 0) return false;
        var ext = Path.GetExtension(files[0]).ToLowerInvariant();

        return (ext, actionId) switch
        {
            (".md" or ".markdown", ActionIds.ToHtml or ActionIds.ToTxt or ActionIds.ToDocx) => true,
            (".html" or ".htm", ActionIds.ToMarkdown or ActionIds.ToTxt) => true,
            (".txt", ActionIds.ToHtml or ActionIds.ToMarkdown or ActionIds.ToDocx) => true,
            (".docx", ActionIds.ToTxt) => true,
            _ => false
        };
    }

    public Task<ConversionResult> ConvertAsync(
        string actionId,
        IReadOnlyList<string> files,
        AppSettings settings,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var outputs = new List<string>();
            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();
                outputs.Add(ConvertSingle(actionId, file, settings));
            }
            return ConversionResult.Ok(outputs);
        }, ct);
    }

    private static string ConvertSingle(string actionId, string filePath, AppSettings settings)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        return (ext, actionId) switch
        {
            (".md" or ".markdown", ActionIds.ToHtml) => MdToHtml(filePath, settings),
            (".md" or ".markdown", ActionIds.ToTxt) => MdToTxt(filePath, settings),
            (".md" or ".markdown", ActionIds.ToDocx) => TextToDocx(MdToPlainLines(File.ReadAllText(filePath)), filePath, settings),
            (".html" or ".htm", ActionIds.ToMarkdown) => HtmlToMd(filePath, settings),
            (".html" or ".htm", ActionIds.ToTxt) => HtmlToTxt(filePath, settings),
            (".txt", ActionIds.ToHtml) => TxtToHtml(filePath, settings),
            (".txt", ActionIds.ToMarkdown) => TxtToMd(filePath, settings),
            (".txt", ActionIds.ToDocx) => TextToDocx(File.ReadAllLines(filePath), filePath, settings),
            (".docx", ActionIds.ToTxt) => DocxToTxt(filePath, settings),
            _ => throw new NotSupportedException($"Конвертация {ext} -> {actionId} не поддерживается.")
        };
    }

    private static string MdToHtml(string filePath, AppSettings settings)
    {
        var md = File.ReadAllText(filePath, Encoding.UTF8);
        var body = Markdown.ToHtml(md, MdPipeline);
        var title = WebUtility.HtmlEncode(Path.GetFileNameWithoutExtension(filePath));
        var html = $$"""
            <!DOCTYPE html>
            <html lang="ru">
            <head>
              <meta charset="utf-8" />
              <title>{{title}}</title>
              <style>
                body { font-family: 'Segoe UI', system-ui, sans-serif; max-width: 820px; margin: 40px auto; padding: 0 20px; line-height: 1.6; color: #1e2430; }
                pre, code { background: #f3f5f8; border-radius: 6px; padding: 2px 6px; }
                pre { padding: 14px; overflow-x: auto; }
                table { border-collapse: collapse; width: 100%; }
                th, td { border: 1px solid #d5dbe5; padding: 8px 10px; }
              </style>
            </head>
            <body>
            {{body}}
            </body>
            </html>
            """;

        var outPath = OutputPathResolver.ResolveFilePath(filePath, ".html", settings.ConflictPolicy);
        File.WriteAllText(outPath, html, Encoding.UTF8);
        return outPath;
    }

    private static string MdToTxt(string filePath, AppSettings settings)
    {
        var md = File.ReadAllText(filePath, Encoding.UTF8);
        var plain = Markdown.ToPlainText(md, MdPipeline);
        var outPath = OutputPathResolver.ResolveFilePath(filePath, ".txt", settings.ConflictPolicy);
        File.WriteAllText(outPath, plain, new UTF8Encoding(true));
        return outPath;
    }

    private static string[] MdToPlainLines(string md) =>
        Markdown.ToPlainText(md, MdPipeline).Split(["\r\n", "\n"], StringSplitOptions.None);

    private static string HtmlToMd(string filePath, AppSettings settings)
    {
        var html = File.ReadAllText(filePath, Encoding.UTF8);
        var converter = new ReverseMarkdown.Converter(new ReverseMarkdown.Config
        {
            GithubFlavored = true
        });
        converter.Config.Tags.Unknown = ReverseMarkdown.Config.UnknownTagsOption.Bypass;
        converter.Config.Formatting.RemoveComments = true;
        var md = converter.Convert(html).Trim();
        var outPath = OutputPathResolver.ResolveFilePath(filePath, ".md", settings.ConflictPolicy);
        File.WriteAllText(outPath, md + Environment.NewLine, Encoding.UTF8);
        return outPath;
    }

    private static string HtmlToTxt(string filePath, AppSettings settings)
    {
        var html = File.ReadAllText(filePath, Encoding.UTF8);
        var noScripts = ScriptStyleRegex().Replace(html, " ");
        var withBreaks = BlockTagRegex().Replace(noScripts, "\n");
        var stripped = AnyTagRegex().Replace(withBreaks, string.Empty);
        var decoded = WebUtility.HtmlDecode(stripped);
        var normalized = MultiBlankLineRegex().Replace(decoded, "\n\n").Trim();

        var outPath = OutputPathResolver.ResolveFilePath(filePath, ".txt", settings.ConflictPolicy);
        File.WriteAllText(outPath, normalized + Environment.NewLine, new UTF8Encoding(true));
        return outPath;
    }

    private static string TxtToHtml(string filePath, AppSettings settings)
    {
        var text = File.ReadAllText(filePath, Encoding.UTF8);
        var title = WebUtility.HtmlEncode(Path.GetFileNameWithoutExtension(filePath));
        var encoded = WebUtility.HtmlEncode(text);
        var html = $$"""
            <!DOCTYPE html>
            <html lang="ru">
            <head>
              <meta charset="utf-8" />
              <title>{{title}}</title>
              <style>
                body { font-family: 'Segoe UI', system-ui, sans-serif; max-width: 820px; margin: 40px auto; padding: 0 20px; line-height: 1.55; color: #1e2430; }
                pre { white-space: pre-wrap; font-family: inherit; }
              </style>
            </head>
            <body><pre>{{encoded}}</pre></body>
            </html>
            """;

        var outPath = OutputPathResolver.ResolveFilePath(filePath, ".html", settings.ConflictPolicy);
        File.WriteAllText(outPath, html, Encoding.UTF8);
        return outPath;
    }

    private static string TxtToMd(string filePath, AppSettings settings)
    {
        var text = File.ReadAllText(filePath, Encoding.UTF8);
        var outPath = OutputPathResolver.ResolveFilePath(filePath, ".md", settings.ConflictPolicy);
        File.WriteAllText(outPath, text, Encoding.UTF8);
        return outPath;
    }

    private static string DocxToTxt(string filePath, AppSettings settings)
    {
        var sb = new StringBuilder();
        using (var doc = WordprocessingDocument.Open(filePath, isEditable: false))
        {
            var body = doc.MainDocumentPart?.Document?.Body;
            if (body is not null)
            {
                foreach (var para in body.Descendants<Paragraph>())
                {
                    sb.AppendLine(para.InnerText);
                }
            }
        }

        var outPath = OutputPathResolver.ResolveFilePath(filePath, ".txt", settings.ConflictPolicy);
        File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(true));
        return outPath;
    }

    private static string TextToDocx(IEnumerable<string> lines, string sourcePath, AppSettings settings)
    {
        var outPath = OutputPathResolver.ResolveFilePath(sourcePath, ".docx", settings.ConflictPolicy);
        using (var doc = WordprocessingDocument.Create(outPath, WordprocessingDocumentType.Document))
        {
            var mainPart = doc.AddMainDocumentPart();
            mainPart.Document = new Document(new Body());
            var body = mainPart.Document.Body!;

            foreach (var line in lines)
            {
                body.AppendChild(new Paragraph(new Run(new Text(line)
                {
                    Space = SpaceProcessingModeValues.Preserve
                })));
            }

            mainPart.Document.Save();
        }
        return outPath;
    }

    [GeneratedRegex(@"<(script|style)[^>]*>[\s\S]*?</\1>", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptStyleRegex();

    [GeneratedRegex(@"</?(p|div|br|li|tr|h[1-6]|blockquote)[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockTagRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex AnyTagRegex();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex MultiBlankLineRegex();
}
