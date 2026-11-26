using RadialConvert.Core.Conversion;
using RadialConvert.Core.Settings;
using Xunit;

namespace RadialConvert.Core.Tests;

public class RadialMenuBuilderTests
{
    [Fact]
    public void SinglePdf_ShowsFourAdaptiveSectionsWithoutMerge()
    {
        var model = RadialMenuBuilder.Build([@"C:\docs\report.pdf"], new AppSettings());

        Assert.True(model.IsSupported);
        Assert.Equal("PDF", model.CenterTitle);
        Assert.Equal(4, model.Sections.Count);
        Assert.Contains(model.Sections, s => s.Title == "Документ" && s.Actions.Any(a => a.Id == ActionIds.ToDocx));
        Assert.Contains(model.Sections, s => s.Title == "Картинки" && s.Actions.Any(a => a.Id == ActionIds.PdfToPng));
        Assert.Contains(model.Sections, s => s.Title == "Текст" && s.Actions.Any(a => a.Id == ActionIds.ToTxt));
        var tools = Assert.Single(model.Sections, s => s.Id == "tools");
        Assert.DoesNotContain(tools.Actions, a => a.Id == ActionIds.PdfMerge);
    }

    [Fact]
    public void MultiplePdfs_IncludesMergeAction()
    {
        var model = RadialMenuBuilder.Build([@"C:\a.pdf", @"C:\b.pdf"], new AppSettings());

        Assert.True(model.IsSupported);
        Assert.Equal("2 файла", model.CenterTitle);
        var tools = Assert.Single(model.Sections, s => s.Id == "tools");
        Assert.Contains(tools.Actions, a => a.Id == ActionIds.PdfMerge);
    }

    [Fact]
    public void PngImage_ExcludesPngFromFormatSection_IncludesPdfResizeCompress()
    {
        var model = RadialMenuBuilder.Build([@"C:\img\photo.png"], new AppSettings());

        Assert.True(model.IsSupported);
        var format = Assert.Single(model.Sections, s => s.Id == "format");
        Assert.DoesNotContain(format.Actions, a => a.Id == ActionIds.ImgToPng);
        Assert.Contains(format.Actions, a => a.Id == ActionIds.ImgToJpg);
        Assert.Contains(format.Actions, a => a.Id == ActionIds.ImgToIco);
        Assert.Contains(model.Sections, s => s.Id == "doc" && s.Actions.Any(a => a.Id == ActionIds.ImgToPdf));
        Assert.Contains(model.Sections, s => s.Id == "resize");
        Assert.Contains(model.Sections, s => s.Id == "compress");
    }

    [Fact]
    public void DisabledActions_AreFilteredOutAndEmptySectionsPruned()
    {
        var settings = new AppSettings
        {
            DisabledActionIds = [ActionIds.ToTxt]
        };

        var model = RadialMenuBuilder.Build([@"C:\docs\report.pdf"], settings);

        Assert.DoesNotContain(model.Sections, s => s.Id == "text");
    }

    [Fact]
    public void UnsupportedExtension_ReturnsIsSupportedFalse()
    {
        var model = RadialMenuBuilder.Build([@"C:\bin\app.exe"], new AppSettings());
        Assert.False(model.IsSupported);
        Assert.Empty(model.Sections);
    }

    [Fact]
    public void VideoMp4_ShowsVideoAudioAndCompressWithoutMp4InVideo()
    {
        var model = RadialMenuBuilder.Build([@"C:\videos\clip.mp4"], new AppSettings());
        Assert.True(model.IsSupported);
        Assert.Equal("MP4", model.CenterTitle);
        var vid = Assert.Single(model.Sections, s => s.Id == "video");
        Assert.DoesNotContain(vid.Actions, a => a.Id == ActionIds.VidToMp4);
        Assert.Contains(vid.Actions, a => a.Id == ActionIds.VidToGif);
        Assert.Contains(model.Sections, s => s.Id == "audio" && s.Actions.Any(a => a.Id == ActionIds.AudToMp3));
        Assert.Contains(model.Sections, s => s.Id == "compress" && s.Actions.Any(a => a.Id == ActionIds.VidCompress));
    }

    [Fact]
    public void ArchiveTarGz_ShowsExtractAndRepackWithoutTarGz()
    {
        var model = RadialMenuBuilder.Build([@"C:\arc\backup.tar.gz"], new AppSettings());
        Assert.True(model.IsSupported);
        Assert.Equal("TAR.GZ", model.CenterTitle);
        Assert.Contains(model.Sections, s => s.Id == "extract" && s.Actions.Any(a => a.Id == ActionIds.ArcExtract));
        var repack = Assert.Single(model.Sections, s => s.Id == "repack");
        Assert.DoesNotContain(repack.Actions, a => a.Id == ActionIds.ArcToTarGz);
        Assert.Contains(repack.Actions, a => a.Id == ActionIds.ArcToZip);
        Assert.Contains(repack.Actions, a => a.Id == ActionIds.ArcTo7z);
    }
}
