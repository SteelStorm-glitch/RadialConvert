using RadialConvert.Core.Settings;

namespace RadialConvert.Core.Conversion;

public interface IConverter
{
    bool CanHandle(string actionId, IReadOnlyList<string> files);
    Task<ConversionResult> ConvertAsync(
        string actionId,
        IReadOnlyList<string> files,
        AppSettings settings,
        CancellationToken ct = default);
}

public interface IProgressConverter : IConverter
{
    Task<ConversionResult> ConvertAsync(
        string actionId,
        IReadOnlyList<string> files,
        AppSettings settings,
        IProgress<double>? progress,
        CancellationToken ct = default);
}
