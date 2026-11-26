namespace RadialConvert.Core.Conversion;

public sealed record RadialAction(
    string Id,
    string Label,
    string ShortLabel,
    string TargetExtension,
    string Description,
    string CategoryId,
    bool IsBatchAction = false);

public sealed record RadialSection(
    string Id,
    string Title,
    string IconGlyph,
    IReadOnlyList<RadialAction> Actions);

public sealed class RadialMenuModel
{
    public string CenterTitle { get; init; } = string.Empty;
    public string CenterSubtitle { get; init; } = string.Empty;
    public IReadOnlyList<RadialSection> Sections { get; init; } = [];
    public IReadOnlyList<string> Files { get; init; } = [];
    public bool IsSupported => Sections.Count > 0;
}

public sealed record ConversionResult(
    bool Success,
    IReadOnlyList<string> OutputPaths,
    string? ErrorMessage = null)
{
    public string? PrimaryOutputPath => OutputPaths.FirstOrDefault();

    public static ConversionResult Ok(params string[] outputs) =>
        new(true, outputs, null);

    public static ConversionResult Ok(IReadOnlyList<string> outputs) =>
        new(true, outputs, null);

    public static ConversionResult Fail(string error) =>
        new(false, [], error);
}
