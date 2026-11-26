using System.IO.Compression;
using System.Text;
using RadialConvert.Core.Conversion;
using RadialConvert.Core.Settings;
using Xunit;

namespace RadialConvert.Core.Tests;

public class ArchiveConversionTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"rc_arc_test_{Guid.NewGuid():N}");
    private readonly ConversionService _service = new();
    private readonly AppSettings _settings = new();

    public ArchiveConversionTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    private string CreateSampleZip(string name)
    {
        var srcFolder = Path.Combine(_tempDir, "src_content");
        Directory.CreateDirectory(Path.Combine(srcFolder, "sub"));
        File.WriteAllText(Path.Combine(srcFolder, "readme.txt"), "Привет RadialConvert!", Encoding.UTF8);
        File.WriteAllText(Path.Combine(srcFolder, "sub", "data.json"), """{"ok":true}""", Encoding.UTF8);

        var zipPath = Path.Combine(_tempDir, name);
        ZipFile.CreateFromDirectory(srcFolder, zipPath, CompressionLevel.Optimal, includeBaseDirectory: false, Encoding.UTF8);
        return zipPath;
    }

    [Fact]
    public async Task ZipArchive_RepacksTo7zToTarGzToZip_AndExtractsCleanly()
    {
        var zip = CreateSampleZip("bundle.zip");

        // ZIP -> 7Z
        var res7z = await _service.ConvertAsync(new(ActionIds.ArcTo7z, "7Z", "7Z", ".7z", "", "repack"), [zip], _settings);
        Assert.True(res7z.Success, res7z.ErrorMessage);
        var path7z = Assert.Single(res7z.OutputPaths);
        Assert.EndsWith(".7z", path7z, StringComparison.OrdinalIgnoreCase);

        // 7Z -> TAR.GZ
        var resTarGz = await _service.ConvertAsync(new(ActionIds.ArcToTarGz, "TAR.GZ", "TAR.GZ", ".tar.gz", "", "repack"), [path7z], _settings);
        Assert.True(resTarGz.Success, resTarGz.ErrorMessage);
        var pathTarGz = Assert.Single(resTarGz.OutputPaths);
        Assert.EndsWith(".tar.gz", pathTarGz, StringComparison.OrdinalIgnoreCase);

        // TAR.GZ -> ZIP (should get auto-suffixed since bundle.zip already exists, and NOT become bundle.tar.zip)
        var resZip2 = await _service.ConvertAsync(new(ActionIds.ArcToZip, "ZIP", "ZIP", ".zip", "", "repack"), [pathTarGz], _settings);
        Assert.True(resZip2.Success, resZip2.ErrorMessage);
        var pathZip2 = Assert.Single(resZip2.OutputPaths);
        Assert.EndsWith("bundle (1).zip", pathZip2, StringComparison.OrdinalIgnoreCase);

        // Extract TAR.GZ into folder
        var extractRes = await _service.ConvertAsync(new(ActionIds.ArcExtract, "Распаковать", "В папку", "", "", "extract"), [pathTarGz], _settings);
        Assert.True(extractRes.Success, extractRes.ErrorMessage);
        var outDir = Assert.Single(extractRes.OutputPaths);
        Assert.True(Directory.Exists(outDir));
        Assert.Equal("Привет RadialConvert!", File.ReadAllText(Path.Combine(outDir, "readme.txt"), Encoding.UTF8));
        Assert.Equal("""{"ok":true}""", File.ReadAllText(Path.Combine(outDir, "sub", "data.json"), Encoding.UTF8));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
