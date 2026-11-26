using System.Drawing;
using System.Drawing.Imaging;
using RadialConvert.Core.Settings;
using RadialConvert.Core.Utilities;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using Image = SixLabors.ImageSharp.Image;

namespace RadialConvert.Core.Conversion.Converters;

/// <summary>
/// Converts, resizes, and compresses raster images using SixLabors.ImageSharp.
/// </summary>
public sealed class ImageConverter : IConverter
{
    private static readonly HashSet<string> SupportedActions = new(StringComparer.OrdinalIgnoreCase)
    {
        ActionIds.ImgToPng,
        ActionIds.ImgToJpg,
        ActionIds.ImgToWebp,
        ActionIds.ImgToBmp,
        ActionIds.ImgToIco,
        ActionIds.ImgResize75,
        ActionIds.ImgResize50,
        ActionIds.ImgResize1920,
        ActionIds.ImgResize1080,
        ActionIds.ImgCompressJpg,
        ActionIds.ImgCompressWebp
    };

    public bool CanHandle(string actionId, IReadOnlyList<string> files) =>
        SupportedActions.Contains(actionId) && files.Count > 0;

    public async Task<ConversionResult> ConvertAsync(
        string actionId,
        IReadOnlyList<string> files,
        AppSettings settings,
        CancellationToken ct = default)
    {
        var outputs = new List<string>();
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            var output = await Task.Run(() => ConvertSingle(actionId, file, settings), ct).ConfigureAwait(false);
            outputs.Add(output);
        }

        return ConversionResult.Ok(outputs);
    }

    internal static Image<Rgba32> LoadImageNormalized(string filePath)
    {
        var ext = Path.GetExtension(filePath);
        if (ext.Equals(".ico", StringComparison.OrdinalIgnoreCase))
        {
            using var icon = new Icon(filePath, 256, 256);
            using var bmp = icon.ToBitmap();
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            ms.Position = 0;
            return Image.Load<Rgba32>(ms);
        }

        return Image.Load<Rgba32>(filePath);
    }

    private static string ConvertSingle(string actionId, string sourcePath, AppSettings settings)
    {
        using var image = LoadImageNormalized(sourcePath);
        var srcExt = Path.GetExtension(sourcePath);

        switch (actionId)
        {
            case ActionIds.ImgToPng:
            {
                var outPath = OutputPathResolver.ResolveFilePath(sourcePath, ".png", settings.ConflictPolicy);
                image.SaveAsPng(outPath);
                return outPath;
            }
            case ActionIds.ImgToJpg:
            {
                var outPath = OutputPathResolver.ResolveFilePath(sourcePath, ".jpg", settings.ConflictPolicy);
                image.SaveAsJpeg(outPath, new JpegEncoder { Quality = settings.JpegQuality });
                return outPath;
            }
            case ActionIds.ImgToWebp:
            {
                var outPath = OutputPathResolver.ResolveFilePath(sourcePath, ".webp", settings.ConflictPolicy);
                image.SaveAsWebp(outPath, new WebpEncoder { Quality = settings.WebpQuality });
                return outPath;
            }
            case ActionIds.ImgToBmp:
            {
                var outPath = OutputPathResolver.ResolveFilePath(sourcePath, ".bmp", settings.ConflictPolicy);
                image.SaveAsBmp(outPath);
                return outPath;
            }
            case ActionIds.ImgToIco:
            {
                var outPath = OutputPathResolver.ResolveFilePath(sourcePath, ".ico", settings.ConflictPolicy);
                SaveAsIco(image, outPath);
                return outPath;
            }
            case ActionIds.ImgCompressJpg:
            {
                var outPath = OutputPathResolver.ResolveFilePath(sourcePath, ".jpg", settings.ConflictPolicy, "_compressed");
                image.SaveAsJpeg(outPath, new JpegEncoder { Quality = settings.JpegQuality });
                return outPath;
            }
            case ActionIds.ImgCompressWebp:
            {
                var outPath = OutputPathResolver.ResolveFilePath(sourcePath, ".webp", settings.ConflictPolicy, "_compressed");
                image.SaveAsWebp(outPath, new WebpEncoder { Quality = settings.WebpQuality });
                return outPath;
            }
            case ActionIds.ImgResize75:
                return ResizeAndSave(image, sourcePath, srcExt, settings, scale: 0.75, maxEdge: null, suffix: "_75");
            case ActionIds.ImgResize50:
                return ResizeAndSave(image, sourcePath, srcExt, settings, scale: 0.50, maxEdge: null, suffix: "_50");
            case ActionIds.ImgResize1920:
                return ResizeAndSave(image, sourcePath, srcExt, settings, scale: null, maxEdge: 1920, suffix: "_1920px");
            case ActionIds.ImgResize1080:
                return ResizeAndSave(image, sourcePath, srcExt, settings, scale: null, maxEdge: 1080, suffix: "_1080px");
            default:
                throw new NotSupportedException($"Действие {actionId} не поддерживается.");
        }
    }

    private static string ResizeAndSave(
        Image<Rgba32> image,
        string sourcePath,
        string srcExt,
        AppSettings settings,
        double? scale,
        int? maxEdge,
        string suffix)
    {
        var w = image.Width;
        var h = image.Height;
        int newW = w, newH = h;

        if (scale.HasValue)
        {
            newW = Math.Max(1, (int)Math.Round(w * scale.Value));
            newH = Math.Max(1, (int)Math.Round(h * scale.Value));
        }
        else if (maxEdge.HasValue)
        {
            var longest = Math.Max(w, h);
            if (longest > maxEdge.Value)
            {
                var ratio = (double)maxEdge.Value / longest;
                newW = Math.Max(1, (int)Math.Round(w * ratio));
                newH = Math.Max(1, (int)Math.Round(h * ratio));
            }
        }

        if (newW != w || newH != h)
        {
            image.Mutate(ctx => ctx.Resize(newW, newH));
        }

        var targetExt = srcExt.Equals(".ico", StringComparison.OrdinalIgnoreCase) ? ".png" : srcExt;
        var outPath = OutputPathResolver.ResolveFilePath(sourcePath, targetExt, settings.ConflictPolicy, suffix);

        switch (targetExt.ToLowerInvariant())
        {
            case ".jpg":
            case ".jpeg":
                image.SaveAsJpeg(outPath, new JpegEncoder { Quality = settings.JpegQuality });
                break;
            case ".webp":
                image.SaveAsWebp(outPath, new WebpEncoder { Quality = settings.WebpQuality });
                break;
            case ".bmp":
                image.SaveAsBmp(outPath);
                break;
            default:
                image.SaveAsPng(outPath);
                break;
        }

        return outPath;
    }

    private static void SaveAsIco(Image<Rgba32> source, string outPath)
    {
        const int icoSize = 256;
        using var resized = source.Clone(ctx => ctx.Resize(new ResizeOptions
        {
            Size = new SixLabors.ImageSharp.Size(icoSize, icoSize),
            Mode = SixLabors.ImageSharp.Processing.ResizeMode.Pad,
            PadColor = SixLabors.ImageSharp.Color.Transparent
        }));

        using var pngMs = new MemoryStream();
        resized.SaveAsPng(pngMs);
        var pngBytes = pngMs.ToArray();

        using var fs = File.Create(outPath);
        using var bw = new BinaryWriter(fs);
        // ICONDIR (6 bytes)
        bw.Write((ushort)0);
        bw.Write((ushort)1);
        bw.Write((ushort)1);
        // ICONDIRENTRY (16 bytes)
        bw.Write((byte)0); // 0 represents 256px
        bw.Write((byte)0);
        bw.Write((byte)0);
        bw.Write((byte)0);
        bw.Write((ushort)1);
        bw.Write((ushort)32);
        bw.Write((uint)pngBytes.Length);
        bw.Write((uint)22);
        bw.Write(pngBytes);
    }
}
