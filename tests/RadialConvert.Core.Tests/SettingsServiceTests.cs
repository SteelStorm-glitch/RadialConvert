using RadialConvert.Core.Settings;
using Xunit;

namespace RadialConvert.Core.Tests;

public class SettingsServiceTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"rc_settings_test_{Guid.NewGuid():N}");

    public SettingsServiceTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void SaveAndLoad_RoundTripsAllProperties()
    {
        var path = Path.Combine(_tempDir, "settings.json");
        using var svc = new SettingsService(path, enableWatcher: false);

        var updated = new AppSettings
        {
            Theme = RadialThemeMode.Glass,
            AccentColor = "#38CB89",
            InnerRadius = 60,
            JpegQuality = 92,
            PdfRenderDpi = 300,
            DisabledActionIds = ["to-rtf"]
        };
        svc.Save(updated);

        using var reloadedSvc = new SettingsService(path, enableWatcher: false);
        Assert.Equal(RadialThemeMode.Glass, reloadedSvc.Current.Theme);
        Assert.Equal("#38CB89", reloadedSvc.Current.AccentColor);
        Assert.Equal(60, reloadedSvc.Current.InnerRadius);
        Assert.Equal(92, reloadedSvc.Current.JpegQuality);
        Assert.Equal(300, reloadedSvc.Current.PdfRenderDpi);
        Assert.Contains("to-rtf", reloadedSvc.Current.DisabledActionIds);
    }

    [Fact]
    public async Task ExternalFileChange_FiresSettingsChangedHotReload()
    {
        var path = Path.Combine(_tempDir, "settings.json");
        using var svc = new SettingsService(path, enableWatcher: true);

        var tcs = new TaskCompletionSource<AppSettings>(TaskCreationOptions.RunContinuationsAsynchronously);
        svc.SettingsChanged += (_, s) => tcs.TrySetResult(s);

        await Task.Delay(300);
        await File.WriteAllTextAsync(path, """{ "theme": "Light", "accentColor": "#FF6B6B" }""");

        var completed = await Task.WhenAny(tcs.Task, Task.Delay(3000));
        Assert.Same(tcs.Task, completed);
        var reloaded = await tcs.Task;
        Assert.Equal(RadialThemeMode.Light, reloaded.Theme);
        Assert.Equal("#FF6B6B", reloaded.AccentColor);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
