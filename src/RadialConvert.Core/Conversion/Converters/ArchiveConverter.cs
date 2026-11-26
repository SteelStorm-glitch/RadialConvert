using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using RadialConvert.Core.Settings;
using RadialConvert.Core.Utilities;
using SharpCompress.Archives;
using SharpCompress.Common;

namespace RadialConvert.Core.Conversion.Converters;

/// <summary>
/// Extracts and repacks archives (.zip, .7z, .rar, .tar, .tar.gz, .tgz) using SharpCompress, ZipFile, and Windows tar.exe.
/// </summary>
public sealed class ArchiveConverter : IConverter
{
    private static readonly HashSet<string> SupportedActions = new(StringComparer.OrdinalIgnoreCase)
    {
        ActionIds.ArcExtract,
        ActionIds.ArcToZip,
        ActionIds.ArcTo7z,
        ActionIds.ArcToTarGz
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
            var outPath = await Task.Run(() => ProcessSingle(actionId, file, settings, ct), ct).ConfigureAwait(false);
            outputs.Add(outPath);
        }

        return ConversionResult.Ok(outputs);
    }

    internal static string GetArchiveBaseName(string archivePath)
    {
        var fileName = Path.GetFileName(archivePath);
        if (fileName.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase))
        {
            return fileName[..^7];
        }
        if (fileName.EndsWith(".tar.bz2", StringComparison.OrdinalIgnoreCase))
        {
            return fileName[..^8];
        }
        if (fileName.EndsWith(".tar.xz", StringComparison.OrdinalIgnoreCase))
        {
            return fileName[..^7];
        }
        return Path.GetFileNameWithoutExtension(archivePath);
    }

    private static string ProcessSingle(string actionId, string archivePath, AppSettings settings, CancellationToken ct)
    {
        if (actionId.Equals(ActionIds.ArcExtract, StringComparison.OrdinalIgnoreCase))
        {
            var baseDummy = Path.Combine(Path.GetDirectoryName(archivePath) ?? Environment.CurrentDirectory, GetArchiveBaseName(archivePath) + ".arc");
            var destDir = OutputPathResolver.ResolveDirectoryPath(baseDummy, "", settings.ConflictPolicy);
            Directory.CreateDirectory(destDir);
            ExtractArchive(archivePath, destDir, ct);
            return destDir;
        }

        var targetExt = actionId switch
        {
            ActionIds.ArcToZip => ".zip",
            ActionIds.ArcTo7z => ".7z",
            ActionIds.ArcToTarGz => ".tar.gz",
            _ => throw new NotSupportedException($"Действие {actionId} не поддерживается.")
        };

        var stemSource = Path.Combine(Path.GetDirectoryName(archivePath) ?? Environment.CurrentDirectory, GetArchiveBaseName(archivePath) + ".arc");
        var outPath = OutputPathResolver.ResolveFilePath(stemSource, targetExt, settings.ConflictPolicy);

        var stagingDir = Path.Combine(Path.GetTempPath(), $"rc_arc_{Guid.NewGuid():N}");
        Directory.CreateDirectory(stagingDir);
        try
        {
            ExtractArchive(archivePath, stagingDir, ct);
            PackDirectory(stagingDir, outPath, targetExt, ct);
            return outPath;
        }
        finally
        {
            TryDeleteDir(stagingDir);
        }
    }

    private static void ExtractArchive(string archivePath, string destDir, CancellationToken ct)
    {
        if (archivePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            ZipFile.ExtractToDirectory(archivePath, destDir, Encoding.UTF8, overwriteFiles: true);
            return;
        }

        var tarExe = Path.Combine(Environment.SystemDirectory, "tar.exe");
        var isRar = archivePath.EndsWith(".rar", StringComparison.OrdinalIgnoreCase);
        if (!isRar && File.Exists(tarExe))
        {
            var psi = new ProcessStartInfo(tarExe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            psi.ArgumentList.Add("-xf");
            psi.ArgumentList.Add(archivePath);
            psi.ArgumentList.Add("-C");
            psi.ArgumentList.Add(destDir);

            using var proc = Process.Start(psi);
            if (proc is not null)
            {
                proc.StandardError.ReadToEnd();
                proc.WaitForExit();
                ct.ThrowIfCancellationRequested();
                if (proc.ExitCode == 0)
                {
                    return;
                }
            }
        }

        using var archive = ArchiveFactory.Open(archivePath);
        var entries = archive.Entries.Where(e => !e.IsDirectory && !string.IsNullOrEmpty(e.Key)).ToList();
        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();
            entry.WriteToDirectory(destDir, new ExtractionOptions
            {
                ExtractFullPath = true,
                Overwrite = true
            });
        }
    }

    private static void PackDirectory(string sourceDir, string outputArchivePath, string targetExt, CancellationToken ct)
    {
        if (File.Exists(outputArchivePath))
        {
            File.Delete(outputArchivePath);
        }

        if (targetExt.Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            ZipFile.CreateFromDirectory(sourceDir, outputArchivePath, CompressionLevel.Optimal, includeBaseDirectory: false, Encoding.UTF8);
            return;
        }

        var entries = Directory.GetFileSystemEntries(sourceDir)
            .Select(Path.GetFileName)
            .Where(n => !string.IsNullOrEmpty(n))
            .ToList();

        var tarExe = Path.Combine(Environment.SystemDirectory, "tar.exe");
        if (!File.Exists(tarExe))
        {
            throw new InvalidOperationException("Системная утилита tar.exe не найдена для создания 7Z / TAR.GZ.");
        }

        var psi = new ProcessStartInfo(tarExe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            WorkingDirectory = sourceDir
        };
        psi.ArgumentList.Add("-a");
        psi.ArgumentList.Add("-cf");
        psi.ArgumentList.Add(outputArchivePath);

        if (entries.Count == 0)
        {
            // Empty directory: create an empty tar/zip entry gracefully
            psi.ArgumentList.Add("-T");
            psi.ArgumentList.Add("NUL");
        }
        else
        {
            foreach (var entry in entries)
            {
                psi.ArgumentList.Add(entry!);
            }
        }

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException("Не удалось запустить tar.exe.");

        var stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        ct.ThrowIfCancellationRequested();

        if (proc.ExitCode != 0 || !File.Exists(outputArchivePath))
        {
            throw new InvalidOperationException($"Не удалось упаковать архив ({targetExt}): {stderr.Trim()}");
        }
    }

    private static void TryDeleteDir(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { /* ignore */ }
    }
}
