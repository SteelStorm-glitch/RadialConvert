using PdfSharp.Drawing;
using PdfSharp.Pdf;
using RadialConvert.Core.Settings;
using RadialConvert.Core.Utilities;
using SixLabors.ImageSharp;

namespace RadialConvert.Core.Conversion.Converters;

/// <summary>
/// Converts one or multiple images into a single PDF document using PDFsharp.
/// </summary>
public sealed class ImageToPdfConverter : IConverter
{
    public bool CanHandle(string actionId, IReadOnlyList<string> files) =>
        actionId.Equals(ActionIds.ImgToPdf, StringComparison.OrdinalIgnoreCase) && files.Count > 0;

    public Task<ConversionResult> ConvertAsync(
        string actionId,
        IReadOnlyList<string> files,
        AppSettings settings,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var suffix = files.Count > 1 ? "_album" : null;
            var outPath = OutputPathResolver.ResolveFilePath(files[0], ".pdf", settings.ConflictPolicy, suffix);

            using var doc = new PdfDocument();
            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();
                using var img = ImageConverter.LoadImageNormalized(file);
                using var pngStream = new MemoryStream();
                img.SaveAsPng(pngStream);
                pngStream.Position = 0;

                var page = doc.AddPage();
                var widthPt = img.Width * 72.0 / 96.0;
                var heightPt = img.Height * 72.0 / 96.0;
                page.Width = XUnit.FromPoint(widthPt);
                page.Height = XUnit.FromPoint(heightPt);

                using var gfx = XGraphics.FromPdfPage(page);
                using var xImg = XImage.FromStream(pngStream);
                gfx.DrawImage(xImg, 0, 0, widthPt, heightPt);
            }

            doc.Save(outPath);
            return ConversionResult.Ok(outPath);
        }, ct);
    }
}
