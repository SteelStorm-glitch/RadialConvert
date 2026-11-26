using RadialConvert.Core.Conversion;
using RadialConvert.Core.Settings;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using UglyToad.PdfPig;
using Xunit;

namespace RadialConvert.Core.Tests;

public class ImageConversionTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"rc_img_test_{Guid.NewGuid():N}");
    private readonly ConversionService _service = new();
    private readonly AppSettings _settings = new();

    public ImageConversionTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    private string CreateSamplePng(string name, int w = 200, int h = 100)
    {
        var path = Path.Combine(_tempDir, name);
        using var img = new Image<Rgba32>(w, h, new Rgba32(79, 140, 255, 255));
        img.SaveAsPng(path);
        return path;
    }

    [Theory]
    [InlineData(ActionIds.ImgToJpg, ".jpg")]
    [InlineData(ActionIds.ImgToWebp, ".webp")]
    [InlineData(ActionIds.ImgToBmp, ".bmp")]
    [InlineData(ActionIds.ImgToIco, ".ico")]
    public async Task ConvertsPngToTargetFormats(string actionId, string expectedExt)
    {
        var src = CreateSamplePng("sample.png");
        var action = new RadialAction(actionId, expectedExt, expectedExt, expectedExt, "", "format");

        var result = await _service.ConvertAsync(action, [src], _settings);

        Assert.True(result.Success, result.ErrorMessage);
        var outPath = Assert.Single(result.OutputPaths);
        Assert.True(File.Exists(outPath));
        Assert.Equal(expectedExt, Path.GetExtension(outPath), ignoreCase: true);

        if (expectedExt == ".ico")
        {
            var header = File.ReadAllBytes(outPath).Take(4).ToArray();
            Assert.Equal(new byte[] { 0x00, 0x00, 0x01, 0x00 }, header);
        }
    }

    [Fact]
    public async Task Resize50Percent_HalvesDimensions()
    {
        var src = CreateSamplePng("wide.png", 400, 200);
        var action = new RadialAction(ActionIds.ImgResize50, "50%", "50%", "", "", "resize");

        var result = await _service.ConvertAsync(action, [src], _settings);

        Assert.True(result.Success, result.ErrorMessage);
        var outPath = Assert.Single(result.OutputPaths);
        using var resized = Image.Load(outPath);
        Assert.Equal(200, resized.Width);
        Assert.Equal(100, resized.Height);
    }

    [Fact]
    public async Task MultipleImagesToPdf_CreatesMultiPagePdf()
    {
        var p1 = CreateSamplePng("page1.png", 300, 200);
        var p2 = CreateSamplePng("page2.png", 300, 200);
        var action = new RadialAction(ActionIds.ImgToPdf, "Собрать PDF", "PDF", ".pdf", "", "doc", IsBatchAction: true);

        var result = await _service.ConvertAsync(action, [p1, p2], _settings);

        Assert.True(result.Success, result.ErrorMessage);
        var pdfPath = Assert.Single(result.OutputPaths);
        Assert.True(File.Exists(pdfPath));
        using var pdf = PdfDocument.Open(pdfPath);
        Assert.Equal(2, pdf.NumberOfPages);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
