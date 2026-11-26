using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using RadialConvert.Core.Settings;
using RadialConvert.Core.Utilities;
using Timer = System.Threading.Timer;

namespace RadialConvert.Core.Conversion.Converters;

/// <summary>
/// Converts documents via late-bound Microsoft Word COM on an isolated STA thread with strict PID cleanup.
/// </summary>
public sealed class WordComConverter : IConverter
{
    private static readonly SemaphoreSlim WordLock = new(1, 1);

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".docx", ".doc", ".rtf", ".html", ".htm", ".md", ".markdown", ".txt"
    };

    private static readonly HashSet<string> SupportedActions = new(StringComparer.OrdinalIgnoreCase)
    {
        ActionIds.ToPdf,
        ActionIds.ToDocx,
        ActionIds.ToRtf,
        ActionIds.ToHtml,
        ActionIds.ToMarkdown,
        ActionIds.ToTxt
    };

    public bool CanHandle(string actionId, IReadOnlyList<string> files)
    {
        if (files.Count == 0 || !SupportedActions.Contains(actionId))
        {
            return false;
        }

        return files.All(f => SupportedExtensions.Contains(Path.GetExtension(f)));
    }

    public async Task<ConversionResult> ConvertAsync(
        string actionId,
        IReadOnlyList<string> files,
        AppSettings settings,
        CancellationToken ct = default)
    {
        if (Type.GetTypeFromProgID("Word.Application") is null)
        {
            return ConversionResult.Fail("Microsoft Word не найден в системе для этой конвертации.");
        }

        await WordLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var outputs = new List<string>();
            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();
                var outPath = await RunOnStaThreadAsync(() => ConvertSingleFile(actionId, file, settings), ct)
                    .ConfigureAwait(false);
                outputs.Add(outPath);
            }

            return ConversionResult.Ok(outputs);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Word COM conversion failed for {actionId}", ex);
            return ConversionResult.Fail(FormatFriendlyError(ex));
        }
        finally
        {
            WordLock.Release();
        }
    }

    private static Task<string> RunOnStaThreadAsync(Func<string> work, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                if (ct.IsCancellationRequested)
                {
                    tcs.TrySetCanceled(ct);
                    return;
                }
                var result = work();
                tcs.TrySetResult(result);
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return tcs.Task;
    }

    private static string ConvertSingleFile(string actionId, string sourcePath, AppSettings settings)
    {
        // DOCX -> MD converts via Word HTML export then ReverseMarkdown for reliable fidelity.
        if (actionId.Equals(ActionIds.ToMarkdown, StringComparison.OrdinalIgnoreCase))
        {
            var tempHtml = Path.Combine(Path.GetTempPath(), $"rc_{Guid.NewGuid():N}.html");
            try
            {
                ExportViaWord(sourcePath, tempHtml, wdFormat: 10); // wdFormatFilteredHTML
                var html = File.ReadAllText(tempHtml);
                var converter = new ReverseMarkdown.Converter(new ReverseMarkdown.Config
                {
                    GithubFlavored = true
                });
                converter.Config.Tags.Unknown = ReverseMarkdown.Config.UnknownTagsOption.Bypass;
                converter.Config.Formatting.RemoveComments = true;
                var md = converter.Convert(html).Trim();
                var outMd = OutputPathResolver.ResolveFilePath(sourcePath, ".md", settings.ConflictPolicy);
                File.WriteAllText(outMd, md + Environment.NewLine, System.Text.Encoding.UTF8);
                return outMd;
            }
            finally
            {
                TryDelete(tempHtml);
            }
        }

        // For MD -> PDF, render MD to clean HTML first so Word preserves headings, lists, and tables!
        var srcExt = Path.GetExtension(sourcePath);
        string inputForWord = sourcePath;
        string? tempInputHtml = null;
        if (srcExt.Equals(".md", StringComparison.OrdinalIgnoreCase) ||
            srcExt.Equals(".markdown", StringComparison.OrdinalIgnoreCase))
        {
            var mdText = File.ReadAllText(sourcePath, System.Text.Encoding.UTF8);
            var body = Markdig.Markdown.ToHtml(mdText);
            tempInputHtml = Path.Combine(Path.GetTempPath(), $"rc_md_{Guid.NewGuid():N}.html");
            File.WriteAllText(tempInputHtml, $"<html><head><meta charset='utf-8'></head><body>{body}</body></html>", System.Text.Encoding.UTF8);
            inputForWord = tempInputHtml;
        }

        try
        {
            var (targetExt, wdFormat) = actionId switch
            {
                ActionIds.ToPdf => (".pdf", 17),       // wdFormatPDF
                ActionIds.ToDocx => (".docx", 16),     // wdFormatXMLDocument
                ActionIds.ToRtf => (".rtf", 6),        // wdFormatRTF
                ActionIds.ToHtml => (".html", 10),     // wdFormatFilteredHTML
                ActionIds.ToTxt => (".txt", 7),        // wdFormatUnicodeText
                _ => throw new NotSupportedException($"Формат {actionId} не поддерживается.")
            };

            var outPath = OutputPathResolver.ResolveFilePath(sourcePath, targetExt, settings.ConflictPolicy);
            ExportViaWord(inputForWord, outPath, wdFormat);
            return outPath;
        }
        finally
        {
            if (tempInputHtml is not null)
            {
                TryDelete(tempInputHtml);
            }
        }
    }

    private static void ExportViaWord(string inputPath, string outputPath, int wdFormat)
    {
        var wordType = Type.GetTypeFromProgID("Word.Application")
            ?? throw new InvalidOperationException("Microsoft Word не установлен.");

        var beforePids = Process.GetProcessesByName("WINWORD").Select(p => p.Id).ToHashSet();
        object? wordApp = null;
        object? documents = null;
        object? doc = null;
        int? spawnedPid = null;

        // Watchdog ensures hung headless Word instances do not linger beyond 90 seconds.
        using var watchdog = new Timer(_ =>
        {
            if (spawnedPid.HasValue)
            {
                TryKillPid(spawnedPid.Value);
            }
        }, null, TimeSpan.FromSeconds(90), Timeout.InfiniteTimeSpan);

        try
        {
            wordApp = Activator.CreateInstance(wordType)
                ?? throw new InvalidOperationException("Не удалось запустить Microsoft Word.");

            SetProp(wordApp, "Visible", false);
            SetProp(wordApp, "DisplayAlerts", 0); // wdAlertsNone

            documents = GetProp(wordApp, "Documents");
            doc = Invoke(documents!, "Open",
                inputPath,
                false, // ConfirmConversions
                true,  // ReadOnly
                false  // AddToRecentFiles
            );

            // Capture newly spawned WINWORD PID after Open so DCOM startup has completed.
            var afterPids = Process.GetProcessesByName("WINWORD").Select(p => p.Id);
            var matchedPid = afterPids.FirstOrDefault(pid => !beforePids.Contains(pid));
            if (matchedPid != 0)
            {
                spawnedPid = matchedPid;
            }

            if (doc is null)
            {
                throw new InvalidOperationException("Word не смог открыть файл (возможно, он повреждён или защищён паролем).");
            }

            Invoke(doc, "SaveAs2", outputPath, wdFormat);
        }
        finally
        {
            watchdog.Change(Timeout.Infinite, Timeout.Infinite);

            if (!spawnedPid.HasValue)
            {
                var afterPids = Process.GetProcessesByName("WINWORD").Select(p => p.Id);
                var matchedPid = afterPids.FirstOrDefault(pid => !beforePids.Contains(pid));
                if (matchedPid != 0)
                {
                    spawnedPid = matchedPid;
                }
            }

            if (doc is not null)
            {
                try { Invoke(doc, "Close", false); } catch { /* ignore */ }
                ReleaseCom(doc);
            }
            if (documents is not null)
            {
                ReleaseCom(documents);
            }
            if (wordApp is not null)
            {
                try { Invoke(wordApp, "Quit", false); } catch { /* ignore */ }
                ReleaseCom(wordApp);
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();

            if (spawnedPid.HasValue)
            {
                WaitOrKillPid(spawnedPid.Value);
            }
        }
    }

    private static void SetProp(object target, string name, object value) =>
        target.GetType().InvokeMember(name, BindingFlags.SetProperty, null, target, [value]);

    private static object? GetProp(object target, string name) =>
        target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, null);

    private static object? Invoke(object target, string name, params object[] args) =>
        target.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, target, args);

    private static void ReleaseCom(object obj)
    {
        try
        {
            if (Marshal.IsComObject(obj))
            {
                Marshal.FinalReleaseComObject(obj);
            }
        }
        catch
        {
            // Ignore release errors.
        }
    }

    private static void WaitOrKillPid(int pid)
    {
        try
        {
            using var proc = Process.GetProcessById(pid);
            if (!proc.HasExited && proc.ProcessName.Equals("WINWORD", StringComparison.OrdinalIgnoreCase))
            {
                if (!proc.WaitForExit(1500))
                {
                    proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(1000);
                }
            }
        }
        catch
        {
            // Process already exited cleanly.
        }
    }

    private static void TryKillPid(int pid)
    {
        try
        {
            using var proc = Process.GetProcessById(pid);
            if (!proc.HasExited && proc.ProcessName.Equals("WINWORD", StringComparison.OrdinalIgnoreCase))
            {
                proc.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Process already exited cleanly.
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* ignore */ }
    }

    private static string FormatFriendlyError(Exception ex)
    {
        var inner = ex.InnerException ?? ex;
        if (inner is COMException comEx)
        {
            return $"Ошибка Microsoft Word (0x{comEx.HResult:X8}). Возможно, файл защищён паролем или открыт в другой программе.";
        }
        return inner.Message;
    }
}
