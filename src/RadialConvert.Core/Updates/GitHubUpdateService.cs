using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RadialConvert.Core.Updates;

public static class AppVersion
{
    public const string CurrentString = "1.1.0";

    public static Version Current
    {
        get
        {
            var attr = Assembly.GetEntryAssembly()?.GetName().Version;
            return attr is not null && attr.Major >= 1
                ? new Version(attr.Major, attr.Minor, Math.Max(0, attr.Build))
                : Version.Parse(CurrentString);
        }
    }
}

public enum UpdateStatus
{
    NotConfigured,
    UpToDate,
    UpdateAvailable,
    Error
}

public sealed record UpdateCheckResult(
    UpdateStatus Status,
    string CurrentVersion,
    string? LatestVersion = null,
    string? ReleaseNotes = null,
    string? DownloadUrl = null,
    string? AssetName = null,
    long AssetSizeBytes = 0,
    string? ReleasePageUrl = null,
    string? ErrorMessage = null);

public sealed partial class GitHubUpdateService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("RadialConvert", AppVersion.CurrentString));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public static bool IsValidRepoSlug(string? repoSlug) =>
        !string.IsNullOrWhiteSpace(repoSlug) && RepoSlugRegex().IsMatch(repoSlug.Trim());

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(string? repoSlug, CancellationToken ct = default)
    {
        var current = AppVersion.Current;
        var currentStr = $"{current.Major}.{current.Minor}.{current.Build}";

        if (!IsValidRepoSlug(repoSlug))
        {
            return new UpdateCheckResult(
                UpdateStatus.NotConfigured,
                currentStr,
                ErrorMessage: "Укажите репозиторий GitHub в формате owner/repo.");
        }

        var slug = repoSlug!.Trim().Trim('/');
        var apiUrl = $"https://api.github.com/repos/{slug}/releases/latest";

        try
        {
            using var resp = await Http.GetAsync(apiUrl, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                var reason = resp.StatusCode == System.Net.HttpStatusCode.NotFound
                    ? "Репозиторий или релизы не найдены на GitHub."
                    : $"GitHub вернул статус {(int)resp.StatusCode}.";
                return new UpdateCheckResult(UpdateStatus.Error, currentStr, ErrorMessage: reason);
            }

            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
            var root = doc.RootElement;

            var tagName = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() ?? "" : "";
            var releaseBody = root.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString() ?? "" : "";
            var htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() : null;

            var latestParsed = ParseVersion(tagName);
            if (latestParsed is null)
            {
                return new UpdateCheckResult(UpdateStatus.Error, currentStr, ErrorMessage: $"Некорректный тег релиза: {tagName}");
            }

            string? downloadUrl = null;
            string? assetName = null;
            long assetSize = 0;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                // Prefer RadialConvert.Setup.exe or any *Setup*.exe, then any .exe
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    var dl = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                    var sz = asset.TryGetProperty("size", out var s) ? s.GetInt64() : 0;
                    if (string.IsNullOrEmpty(dl)) continue;

                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        downloadUrl = dl;
                        assetName = name;
                        assetSize = sz;
                        if (name.Contains("Setup", StringComparison.OrdinalIgnoreCase))
                        {
                            break;
                        }
                    }
                }
            }

            var latestStr = $"{latestParsed.Major}.{latestParsed.Minor}.{latestParsed.Build}";
            if (latestParsed > current)
            {
                return new UpdateCheckResult(
                    UpdateStatus.UpdateAvailable,
                    currentStr,
                    latestStr,
                    releaseBody,
                    downloadUrl,
                    assetName,
                    assetSize,
                    htmlUrl);
            }

            return new UpdateCheckResult(
                UpdateStatus.UpToDate,
                currentStr,
                latestStr,
                releaseBody,
                downloadUrl,
                assetName,
                assetSize,
                htmlUrl);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(UpdateStatus.Error, currentStr, ErrorMessage: ex.Message);
        }
    }

    public async Task<string> DownloadInstallerAsync(
        UpdateCheckResult update,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(update.DownloadUrl))
        {
            throw new InvalidOperationException("В релизе на GitHub не прикреплён .exe установщик.");
        }

        var safeName = string.IsNullOrWhiteSpace(update.AssetName) ? "RadialConvert.Setup.exe" : update.AssetName;
        var destPath = Path.Combine(Path.GetTempPath(), $"RC_Update_{update.LatestVersion ?? "latest"}_{safeName}");

        using var resp = await Http.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        var totalBytes = resp.Content.Headers.ContentLength ?? update.AssetSizeBytes;
        await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var dst = File.Create(destPath);

        var buffer = new byte[81920];
        long readTotal = 0;
        int read;
        while ((read = await src.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            await dst.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            readTotal += read;
            if (totalBytes > 0)
            {
                progress?.Report(Math.Clamp((double)readTotal / totalBytes * 100.0, 0, 100));
            }
        }

        progress?.Report(100);
        return destPath;
    }

    public static void LaunchInstallerAndExit(string installerPath, bool silent = true)
    {
        var args = silent ? "/silent /relaunch" : "";
        Process.Start(new ProcessStartInfo(installerPath, args) { UseShellExecute = true });
    }

    private static Version? ParseVersion(string raw)
    {
        var clean = raw.Trim().TrimStart('v', 'V', '.', ' ');
        var dash = clean.IndexOf('-');
        if (dash >= 0) clean = clean[..dash];
        if (!Version.TryParse(clean, out var v)) return null;
        return new Version(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));
    }

    [GeneratedRegex(@"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")]
    private static partial Regex RepoSlugRegex();
}
