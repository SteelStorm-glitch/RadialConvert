using RadialConvert.Core.Conversion.Converters;
using RadialConvert.Core.Settings;
using RadialConvert.Core.Utilities;

namespace RadialConvert.Core.Conversion;

/// <summary>
/// Dispatches conversion actions to the most appropriate fast or COM-backed converter.
/// </summary>
public sealed class ConversionService
{
    private readonly IReadOnlyList<IConverter> _converters;

    public ConversionService()
    {
        // Order matters: pure-managed converters run before Word COM fallback.
        _converters =
        [
            new Converters.ImageConverter(),
            new ImageToPdfConverter(),
            new PdfToolsConverter(),
            new MarkupTextConverter(),
            new MediaConverter(),
            new ArchiveConverter(),
            new WordComConverter()
        ];
    }

    public Task<ConversionResult> ConvertAsync(
        RadialAction action,
        IReadOnlyList<string> files,
        AppSettings settings,
        CancellationToken ct = default) =>
        ConvertAsync(action, files, settings, progress: null, ct);

    public async Task<ConversionResult> ConvertAsync(
        RadialAction action,
        IReadOnlyList<string> files,
        AppSettings settings,
        IProgress<double>? progress,
        CancellationToken ct = default)
    {
        if (files.Count == 0)
        {
            return ConversionResult.Fail("Не выбраны файлы для конвертации.");
        }

        foreach (var file in files)
        {
            if (!File.Exists(file))
            {
                return ConversionResult.Fail($"Файл не найден: {Path.GetFileName(file)}");
            }
        }

        var converter = _converters.FirstOrDefault(c => c.CanHandle(action.Id, files));
        if (converter is null)
        {
            return ConversionResult.Fail($"Нет доступного конвертера для действия «{action.Label}».");
        }

        try
        {
            AppLogger.Info($"Starting conversion {action.Id} for {files.Count} file(s): {string.Join(", ", files)}");
            progress?.Report(5);
            var result = converter is IProgressConverter progConverter
                ? await progConverter.ConvertAsync(action.Id, files, settings, progress, ct).ConfigureAwait(false)
                : await converter.ConvertAsync(action.Id, files, settings, ct).ConfigureAwait(false);
            if (result.Success)
            {
                progress?.Report(100);
                AppLogger.Info($"Conversion {action.Id} succeeded -> {string.Join(", ", result.OutputPaths)}");
            }
            else
            {
                AppLogger.Error($"Conversion {action.Id} failed: {result.ErrorMessage}");
            }
            return result;
        }
        catch (OperationCanceledException)
        {
            return ConversionResult.Fail("Конвертация отменена.");
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Unhandled error during {action.Id}", ex);
            return ConversionResult.Fail(ex.Message);
        }
    }
}
