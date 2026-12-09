namespace SharedKernel.CI;

/// <summary>Specifies the committed source selection, recorded symbols and outputs of a coverage check.</summary>
public sealed class CoverageVerificationOptions
{
    /// <summary>Gets the commit to compare with HEAD, or null to measure every tracked source selected by the coverage policy.</summary>
    public string? BaseRevision { get; init; }

    /// <summary>Gets the verified symbol evidence input path, relative to the repository root.</summary>
    public string SymbolEvidencePath { get; init; } = CoverageVerifier.DefaultSymbolEvidencePath;

    /// <summary>Gets the gate receipt path, relative to the repository root.</summary>
    public string GateEvidencePath { get; init; } = CoverageVerifier.DefaultGateEvidencePath;

    /// <summary>Gets a value indicating whether to print the individual sources' uncovered lines and conditions.</summary>
    public bool Details { get; init; }

    /// <summary>Gets the optional JSON path for the per-source coverage details.</summary>
    public string? DetailsPath { get; init; }
}
