using RadialConvert.Core.Settings;
using RadialConvert.Core.Utilities;
using Xunit;

namespace RadialConvert.Core.Tests;

public class OutputPathResolverTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"rc_path_test_{Guid.NewGuid():N}");

    public OutputPathResolverTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void ResolveFilePath_AppendsIncrementalNumber_OnAutoSuffix()
    {
        var src = Path.Combine(_tempDir, "contract.pdf");
        File.WriteAllText(src, "pdf");

        var first = OutputPathResolver.ResolveFilePath(src, ".docx", ConflictPolicy.AutoSuffix);
        Assert.Equal(Path.Combine(_tempDir, "contract.docx"), first);

        File.WriteAllText(first, "doc1");
        var second = OutputPathResolver.ResolveFilePath(src, ".docx", ConflictPolicy.AutoSuffix);
        Assert.Equal(Path.Combine(_tempDir, "contract (1).docx"), second);

        File.WriteAllText(second, "doc2");
        var third = OutputPathResolver.ResolveFilePath(src, ".docx", ConflictPolicy.AutoSuffix);
        Assert.Equal(Path.Combine(_tempDir, "contract (2).docx"), third);
    }

    [Fact]
    public void ResolveFilePath_OverwritesExistingWhenPolicyIsOverwrite()
    {
        var src = Path.Combine(_tempDir, "notes.md");
        var existing = Path.Combine(_tempDir, "notes.html");
        File.WriteAllText(src, "# Hi");
        File.WriteAllText(existing, "<html></html>");

        var resolved = OutputPathResolver.ResolveFilePath(src, ".html", ConflictPolicy.Overwrite);
        Assert.Equal(existing, resolved);
    }

    [Fact]
    public void ResolveDirectoryPath_AppendsSuffixAndNumber()
    {
        var src = Path.Combine(_tempDir, "slides.pdf");
        var dir1 = OutputPathResolver.ResolveDirectoryPath(src, "_pages", ConflictPolicy.AutoSuffix);
        Assert.Equal(Path.Combine(_tempDir, "slides_pages"), dir1);

        Directory.CreateDirectory(dir1);
        var dir2 = OutputPathResolver.ResolveDirectoryPath(src, "_pages", ConflictPolicy.AutoSuffix);
        Assert.Equal(Path.Combine(_tempDir, "slides_pages (1)"), dir2);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
