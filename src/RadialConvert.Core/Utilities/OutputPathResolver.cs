using RadialConvert.Core.Settings;

namespace RadialConvert.Core.Utilities;

/// <summary>
/// Resolves non-colliding output file and folder paths alongside the source file.
/// </summary>
public static class OutputPathResolver
{
    public static string ResolveFilePath(
        string sourcePath,
        string targetExtension,
        ConflictPolicy policy,
        string? nameSuffix = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetExtension);

        var dir = Path.GetDirectoryName(sourcePath) ?? Environment.CurrentDirectory;
        var baseName = Path.GetFileNameWithoutExtension(sourcePath);
        var ext = targetExtension.StartsWith('.') ? targetExtension : "." + targetExtension;
        var stem = string.IsNullOrEmpty(nameSuffix) ? baseName : $"{baseName}{nameSuffix}";

        var candidate = Path.Combine(dir, stem + ext);
        if (policy == ConflictPolicy.Overwrite)
        {
            // Avoid clobbering the exact input file if source and target paths are identical.
            if (!PathsEqual(candidate, sourcePath))
            {
                return candidate;
            }
        }

        if (!File.Exists(candidate) && !PathsEqual(candidate, sourcePath))
        {
            return candidate;
        }

        for (var i = 1; i < 10_000; i++)
        {
            var numbered = Path.Combine(dir, $"{stem} ({i}){ext}");
            if (!File.Exists(numbered) && !PathsEqual(numbered, sourcePath))
            {
                return numbered;
            }
        }

        return Path.Combine(dir, $"{stem}_{Guid.NewGuid():N}{ext}");
    }

    public static string ResolveDirectoryPath(
        string sourcePath,
        string folderSuffix,
        ConflictPolicy policy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        var dir = Path.GetDirectoryName(sourcePath) ?? Environment.CurrentDirectory;
        var baseName = Path.GetFileNameWithoutExtension(sourcePath);
        var folderBase = $"{baseName}{folderSuffix}";
        var candidate = Path.Combine(dir, folderBase);

        if (policy == ConflictPolicy.Overwrite || !Directory.Exists(candidate))
        {
            return candidate;
        }

        for (var i = 1; i < 10_000; i++)
        {
            var numbered = Path.Combine(dir, $"{folderBase} ({i})");
            if (!Directory.Exists(numbered))
            {
                return numbered;
            }
        }

        return Path.Combine(dir, $"{folderBase}_{Guid.NewGuid():N}");
    }

    private static bool PathsEqual(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
}
