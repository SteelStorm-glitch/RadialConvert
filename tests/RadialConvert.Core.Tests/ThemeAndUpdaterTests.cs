using RadialConvert.Core.Settings;
using RadialConvert.Core.Updates;
using Xunit;

namespace RadialConvert.Core.Tests;

public class ThemeAndUpdaterTests
{
    [Fact]
    public void ThemePresets_HasAllSixteenUniquePresets()
    {
        Assert.Equal(16, ThemePresets.All.Count);
        Assert.Equal(16, ThemePresets.All.Select(p => p.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.NotNull(ThemePresets.FindById("winter"));
        Assert.NotNull(ThemePresets.FindById("spring"));
        Assert.NotNull(ThemePresets.FindById("liquid-glass"));
    }

    [Theory]
    [InlineData("SteelStorm/RadialConvert", true)]
    [InlineData("user-1/radial.convert", true)]
    [InlineData("https://github.com/a/b", false)]
    [InlineData("invalid", false)]
    [InlineData("", false)]
    public void GitHubUpdateService_ValidatesRepositorySlug(string slug, bool expected)
    {
        Assert.Equal(expected, GitHubUpdateService.IsValidRepoSlug(slug));
    }

    [Fact]
    public async Task GitHubUpdateService_ReturnsNotConfigured_WhenEmpty()
    {
        var svc = new GitHubUpdateService();
        var res = await svc.CheckForUpdatesAsync("");
        Assert.Equal(UpdateStatus.NotConfigured, res.Status);
    }
}
