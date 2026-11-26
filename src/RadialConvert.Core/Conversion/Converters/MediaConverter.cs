using System.Diagnostics;
using System.Text;
using RadialConvert.Core.Settings;
using RadialConvert.Core.Utilities;

namespace RadialConvert.Core.Conversion.Converters;

/// <summary>
/// Converts video and audio files (including video->GIF and audio extraction) using FFmpeg.
/// </summary>
public sealed class MediaConverter : IConverter
{
    private static readonly HashSet<string> SupportedActions = new(StringComparer.OrdinalIgnoreCase)
    {
        ActionIds.VidToMp4,
        ActionIds.VidToMkv,
        ActionIds.VidToWebm,
        ActionIds.VidToAvi,
        ActionIds.VidToMov,
        ActionIds.VidToGif,
        ActionIds.VidCompress,
        ActionIds.AudToMp3,
        ActionIds.AudToWav,
        ActionIds.AudToOgg,
        ActionIds.AudToFlac,
        ActionIds.AudToM4a
    };

    public bool CanHandle(string actionId, IReadOnlyList<string> files) =>
        SupportedActions.Contains(actionId) && files.Count > 0;

    public async Task<ConversionResult> ConvertAsync(
        string actionId,
        IReadOnlyList<string> files,
        AppSettings settings,
        CancellationToken ct = default)
    {
        var ffmpegPath = FindFfmpegPath();
        if (ffmpegPath is null)
        {
            return ConversionResult.Fail("FFmpeg не найден. Установите FFmpeg или добавьте его в PATH.");
        }

        var outputs = new List<string>();
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            var outPath = await ConvertSingleAsync(ffmpegPath, actionId, file, settings, ct).ConfigureAwait(false);
            outputs.Add(outPath);
        }

        return ConversionResult.Ok(outputs);
    }

    public static string? FindFfmpegPath()
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        if (File.Exists(bundled)) return bundled;

        var wingetLink = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "WinGet", "Links", "ffmpeg.exe");
        if (File.Exists(wingetLink)) return wingetLink;

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim(), "ffmpeg.exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch
            {
                // Ignore malformed PATH entries.
            }
        }

        return null;
    }

    private static async Task<string> ConvertSingleAsync(
        string ffmpegPath,
        string actionId,
        string sourcePath,
        AppSettings settings,
        CancellationToken ct)
    {
        var (ext, suffix, buildArgs) = actionId switch
        {
            ActionIds.VidToMp4 => (".mp4", (string?)null, (Func<string, string, string[]>)((i, o) =>
                ["-y", "-i", i, "-c:v", "libx264", "-preset", "medium", "-crf", "21", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart", o])),

            ActionIds.VidToMkv => (".mkv", null, (i, o) =>
                ["-y", "-i", i, "-c:v", "libx264", "-preset", "medium", "-crf", "20", "-c:a", "aac", "-b:a", "192k", o]),

            ActionIds.VidToWebm => (".webm", null, (i, o) =>
                ["-y", "-i", i, "-c:v", "libvpx-vp9", "-crf", "32", "-b:v", "0", "-row-mt", "1", "-c:a", "libopus", "-b:a", "128k", o]),

            ActionIds.VidToAvi => (".avi", null, (i, o) =>
                ["-y", "-i", i, "-c:v", "mpeg4", "-q:v", "4", "-c:a", "libmp3lame", "-q:a", "3", o]),

            ActionIds.VidToMov => (".mov", null, (i, o) =>
                ["-y", "-i", i, "-c:v", "libx264", "-preset", "medium", "-crf", "20", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "192k", o]),

            ActionIds.VidToGif => (".gif", null, (i, o) =>
                ["-y", "-i", i, "-vf", "fps=15,scale='min(480,iw)':-1:flags=lanczos,split[s0][s1];[s0]palettegen[p];[s1][p]paletteuse", "-loop", "0", o]),

            ActionIds.VidCompress => (".mp4", "_compressed", (i, o) =>
                ["-y", "-i", i, "-c:v", "libx264", "-preset", "medium", "-crf", "27", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "128k", "-movflags", "+faststart", o]),

            ActionIds.AudToMp3 => (".mp3", null, (i, o) =>
                ["-y", "-i", i, "-vn", "-c:a", "libmp3lame", "-q:a", "2", o]),

            ActionIds.AudToWav => (".wav", null, (i, o) =>
                ["-y", "-i", i, "-vn", "-c:a", "pcm_s16le", o]),

            ActionIds.AudToOgg => (".ogg", null, (i, o) =>
                ["-y", "-i", i, "-vn", "-c:a", "libvorbis", "-q:a", "5", o]),

            ActionIds.AudToFlac => (".flac", null, (i, o) =>
                ["-y", "-i", i, "-vn", "-c:a", "flac", o]),

            ActionIds.AudToM4a => (".m4a", null, (i, o) =>
                ["-y", "-i", i, "-vn", "-c:a", "aac", "-b:a", "192k", o]),

            _ => throw new NotSupportedException($"Медиа-действие {actionId} не поддерживается.")
        };

        var outPath = OutputPathResolver.ResolveFilePath(sourcePath, ext, settings.ConflictPolicy, suffix);
        var args = buildArgs(sourcePath, outPath);

        var psi = new ProcessStartInfo(ffmpegPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException("Не удалось запустить процесс FFmpeg.");

        var stderrTask = proc.StandardError.ReadToEndAsync(ct);
        try
        {
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { /* ignore */ }
            TryDeleteFile(outPath);
            throw;
        }

        var stderr = await stderrTask.ConfigureAwait(false);
        if (proc.ExitCode != 0 || !File.Exists(outPath))
        {
            TryDeleteFile(outPath);
            var tail = string.Join(" | ", stderr
                .Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries)
                .TakeLast(4));
            AppLogger.Error($"FFmpeg exited with code {proc.ExitCode}: {tail}");
            throw new InvalidOperationException($"Ошибка FFmpeg (код {proc.ExitCode}): {tail}");
        }

        return outPath;
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* ignore */ }
    }
}
