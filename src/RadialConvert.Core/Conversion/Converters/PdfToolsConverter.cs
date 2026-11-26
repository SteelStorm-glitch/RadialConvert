using System.Text;
using PDFtoImage;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using RadialConvert.Core.Settings;
using RadialConvert.Core.Utilities;
using UglyToad.PdfPig;
using PigPdfDocument = UglyToad.PdfPig.PdfDocument;
using SharpPdfDocument = PdfSharp.Pdf.PdfDocument;

namespace RadialConvert.Core.Conversion.Converters;

/// <summary>
/// Pure-managed PDF operations: PDF to TXT (PdfPig), PDF to PNG/JPG (PDFtoImage), Compress & Merge (PdfSharpCore).
/// </summary>
public sealed class PdfToolsConverter : IConverter
{
    public bool CanHandle(string actionId, IReadOnlyList<string> files)
    {
        if (files.Count == 0) return false;
        if (!files.All(f => Path.GetExtension(f).Equals(".pdf", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return actionId is ActionIds.ToTxt
            or ActionIds.PdfToPng
            or ActionIds.PdfToJpg
            or ActionIds.PdfCompress
            or ActionIds.PdfMerge;
    }

    public Task<ConversionResult> ConvertAsync(
        string actionId,
        IReadOnlyList<string> files,
        AppSettings settings,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            if (actionId == ActionIds.PdfMerge)
            {
                var merged = MergePdfs(files, settings, ct);
                return ConversionResult.Ok(merged);
            }

            var outputs = new List<string>();
            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();
                switch (actionId)
                {
                    case ActionIds.ToTxt:
                        outputs.Add(ExtractText(file, settings));
                        break;
                    case ActionIds.PdfToPng:
                        outputs.AddRange(RenderImages(file, settings, asPng: true, ct));
                        break;
                    case ActionIds.PdfToJpg:
                        outputs.AddRange(RenderImages(file, settings, asPng: false, ct));
                        break;
                    case ActionIds.PdfCompress:
                        outputs.Add(CompressPdf(file, settings));
                        break;
                }
            }

            return ConversionResult.Ok(outputs);
        }, ct);
    }

    private static string ExtractText(string pdfPath, AppSettings settings)
    {
        var outPath = OutputPathResolver.ResolveFilePath(pdfPath, ".txt", settings.ConflictPolicy);
        var sb = new StringBuilder();
        using (var doc = PigPdfDocument.Open(pdfPath))
        {
            var pages = doc.GetPages().ToList();
            for (var i = 0; i < pages.Count; i++)
            {
                if (i > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine($"--- Страница {i + 1} ---");
                }
                sb.AppendLine(pages[i].Text);
            }
        }

        File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return outPath;
    }

    private static List<string> RenderImages(string pdfPath, AppSettings settings, bool asPng, CancellationToken ct)
    {
        var ext = asPng ? ".png" : ".jpg";
        var pdfBytes = File.ReadAllBytes(pdfPath);
        var pageCount = PDFtoImage.Conversion.GetPageCount(pdfBytes);
        var options = new RenderOptions(Dpi: settings.PdfRenderDpi);

        if (pageCount <= 1)
        {
            var outPath = OutputPathResolver.ResolveFilePath(pdfPath, ext, settings.ConflictPolicy);
            if (asPng)
            {
                PDFtoImage.Conversion.SavePng(outPath, pdfBytes, page: 0, options: options);
            }
            else
            {
                PDFtoImage.Conversion.SaveJpeg(outPath, pdfBytes, page: 0, options: options);
            }
            return [outPath];
        }

        var outDir = OutputPathResolver.ResolveDirectoryPath(pdfPath, "_pages", settings.ConflictPolicy);
        Directory.CreateDirectory(outDir);

        var created = new List<string>(pageCount);
        for (var i = 0; i < pageCount; i++)
        {
            ct.ThrowIfCancellationRequested();
            var pageFile = Path.Combine(outDir, $"page_{i + 1:D3}{ext}");
            if (asPng)
            {
                PDFtoImage.Conversion.SavePng(pageFile, pdfBytes, page: i, options: options);
            }
            else
            {
                PDFtoImage.Conversion.SaveJpeg(pageFile, pdfBytes, page: i, options: options);
            }
            created.Add(pageFile);
        }

        return created;
    }

    private static string CompressPdf(string pdfPath, AppSettings settings)
    {
        var outPath = OutputPathResolver.ResolveFilePath(pdfPath, ".pdf", settings.ConflictPolicy, "_compressed");
        using var input = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Import);
        using var output = new SharpPdfDocument();
        output.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
        output.Options.CompressContentStreams = true;
        output.Options.EnableCcittCompressionForBilevelImages = true;
        output.Options.UseFlateDecoderForJpegImages = PdfUseFlateDecoderForJpegImages.Automatic;

        for (var i = 0; i < input.PageCount; i++)
        {
            output.AddPage(input.Pages[i]);
        }

        output.Save(outPath);
        return outPath;
    }

    private static string MergePdfs(IReadOnlyList<string> files, AppSettings settings, CancellationToken ct)
    {
        var outPath = OutputPathResolver.ResolveFilePath(files[0], ".pdf", settings.ConflictPolicy, "_merged");
        using var output = new SharpPdfDocument();

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            using var input = PdfReader.Open(file, PdfDocumentOpenMode.Import);
            for (var i = 0; i < input.PageCount; i++)
            {
                output.AddPage(input.Pages[i]);
            }
        }

        output.Save(outPath);
        return outPath;
    }
}
