using System.Diagnostics;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using PdfSharp.Drawing;
using RadialConvert.Core.Conversion;
using RadialConvert.Core.Settings;
using UglyToad.PdfPig;
using Xunit;
using SharpPdfDocument = PdfSharp.Pdf.PdfDocument;

namespace RadialConvert.Core.Tests;

public class DocumentConversionTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"rc_doc_test_{Guid.NewGuid():N}");
    private readonly ConversionService _service = new();
    private readonly AppSettings _settings = new();

    public DocumentConversionTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    private string CreateSamplePdf(string name, int pages)
    {
        var path = Path.Combine(_tempDir, name);
        using var doc = new SharpPdfDocument();
        for (var i = 0; i < pages; i++)
        {
            var page = doc.AddPage();
            using var gfx = XGraphics.FromPdfPage(page);
            gfx.DrawRectangle(XBrushes.CornflowerBlue, 40, 40, 200, 80);
        }
        doc.Save(path);
        return path;
    }

    private string CreateSampleDocx(string name, string text)
    {
        var path = Path.Combine(_tempDir, name);
        using (var doc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document))
        {
            var main = doc.AddMainDocumentPart();
            main.Document = new Document(new Body(new Paragraph(new Run(new Text(text)))));
            main.Document.Save();
        }
        return path;
    }

    [Fact]
    public async Task MarkdownToHtmlAndTxtAndDocx_AllSucceed()
    {
        var md = Path.Combine(_tempDir, "notes.md");
        await File.WriteAllTextAsync(md, "# Заголовок\n\nПривет **RadialConvert**!");

        var htmlRes = await _service.ConvertAsync(new(ActionIds.ToHtml, "HTML", "HTML", ".html", "", "web"), [md], _settings);
        Assert.True(htmlRes.Success, htmlRes.ErrorMessage);
        Assert.Contains("<strong>RadialConvert</strong>", await File.ReadAllTextAsync(htmlRes.PrimaryOutputPath!));

        var txtRes = await _service.ConvertAsync(new(ActionIds.ToTxt, "TXT", "TXT", ".txt", "", "web"), [md], _settings);
        Assert.True(txtRes.Success, txtRes.ErrorMessage);
        Assert.Contains("RadialConvert", await File.ReadAllTextAsync(txtRes.PrimaryOutputPath!));

        var docxRes = await _service.ConvertAsync(new(ActionIds.ToDocx, "DOCX", "DOCX", ".docx", "", "doc"), [md], _settings);
        Assert.True(docxRes.Success, docxRes.ErrorMessage);
        using var opened = WordprocessingDocument.Open(docxRes.PrimaryOutputPath!, false);
        Assert.Contains("RadialConvert", opened.MainDocumentPart!.Document!.Body!.InnerText);
    }

    [Fact]
    public async Task HtmlToMdAndTxt_Succeed()
    {
        var html = Path.Combine(_tempDir, "page.html");
        await File.WriteAllTextAsync(html, "<html><body><h1>Title</h1><p>Hello <b>World</b></p></body></html>");

        var mdRes = await _service.ConvertAsync(new(ActionIds.ToMarkdown, "MD", "MD", ".md", "", "web"), [html], _settings);
        Assert.True(mdRes.Success, mdRes.ErrorMessage);
        Assert.Contains("**World**", await File.ReadAllTextAsync(mdRes.PrimaryOutputPath!));

        var txtRes = await _service.ConvertAsync(new(ActionIds.ToTxt, "TXT", "TXT", ".txt", "", "web"), [html], _settings);
        Assert.True(txtRes.Success, txtRes.ErrorMessage);
        Assert.Contains("Hello World", await File.ReadAllTextAsync(txtRes.PrimaryOutputPath!));
    }

    [Fact]
    public async Task PdfToPng_SinglePageCreatesFile_MultiPageCreatesFolder()
    {
        var single = CreateSamplePdf("single.pdf", 1);
        var singleRes = await _service.ConvertAsync(new(ActionIds.PdfToPng, "PNG", "PNG", ".png", "", "img"), [single], _settings);
        Assert.True(singleRes.Success, singleRes.ErrorMessage);
        Assert.Single(singleRes.OutputPaths);
        Assert.Equal(Path.Combine(_tempDir, "single.png"), singleRes.PrimaryOutputPath);

        var multi = CreateSamplePdf("multi.pdf", 2);
        var multiRes = await _service.ConvertAsync(new(ActionIds.PdfToPng, "PNG", "PNG", ".png", "", "img"), [multi], _settings);
        Assert.True(multiRes.Success, multiRes.ErrorMessage);
        Assert.Equal(2, multiRes.OutputPaths.Count);
        Assert.True(Directory.Exists(Path.Combine(_tempDir, "multi_pages")));
    }

    [Fact]
    public async Task PdfMergeAndCompress_ProduceValidPdfs()
    {
        var p1 = CreateSamplePdf("one.pdf", 1);
        var p2 = CreateSamplePdf("two.pdf", 2);

        var mergeRes = await _service.ConvertAsync(new(ActionIds.PdfMerge, "Склеить", "Склеить", ".pdf", "", "tools", IsBatchAction: true), [p1, p2], _settings);
        Assert.True(mergeRes.Success, mergeRes.ErrorMessage);
        using (var merged = PdfDocument.Open(mergeRes.PrimaryOutputPath!))
        {
            Assert.Equal(3, merged.NumberOfPages);
        }

        var compRes = await _service.ConvertAsync(new(ActionIds.PdfCompress, "Сжать", "Сжать", ".pdf", "", "tools"), [p2], _settings);
        Assert.True(compRes.Success, compRes.ErrorMessage);
        using var compressed = PdfDocument.Open(compRes.PrimaryOutputPath!);
        Assert.Equal(2, compressed.NumberOfPages);
    }

    [Fact]
    public async Task WordCom_DocxToPdfAndPdfToDocx_RoundTripsWithoutLeakingWinword()
    {
        if (Type.GetTypeFromProgID("Word.Application") is null)
        {
            return;
        }

        var beforeCount = Process.GetProcessesByName("WINWORD").Length;
        var docx = CreateSampleDocx("invoice.docx", "RadialConvert Word Roundtrip 2026");

        var pdfRes = await _service.ConvertAsync(new(ActionIds.ToPdf, "PDF", "PDF", ".pdf", "", "doc"), [docx], _settings);
        Assert.True(pdfRes.Success, pdfRes.ErrorMessage);
        var pdfPath = pdfRes.PrimaryOutputPath!;

        using (var pdf = PdfDocument.Open(pdfPath))
        {
            var text = string.Join(" ", pdf.GetPages().Select(p => p.Text));
            Assert.Contains("RadialConvert Word Roundtrip 2026", text);
        }

        var backDocxRes = await _service.ConvertAsync(new(ActionIds.ToDocx, "DOCX", "DOCX", ".docx", "", "doc"), [pdfPath], _settings);
        Assert.True(backDocxRes.Success, backDocxRes.ErrorMessage);
        using (var reopened = WordprocessingDocument.Open(backDocxRes.PrimaryOutputPath!, false))
        {
            Assert.Contains("RadialConvert", reopened.MainDocumentPart!.Document!.Body!.InnerText);
        }

        var afterCount = Process.GetProcessesByName("WINWORD").Length;
        Assert.True(afterCount <= beforeCount, $"Leaked WINWORD processes: before={beforeCount}, after={afterCount}");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
