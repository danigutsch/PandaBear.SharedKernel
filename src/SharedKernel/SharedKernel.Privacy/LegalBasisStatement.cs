namespace SharedKernel.Privacy;

/// <summary>The legal basis of the processing of one feature that needs no consent.</summary>
public sealed class LegalBasisStatement
{
    /// <summary>Gets or sets the feature, spelled as <see cref="ProcessingDeclaration.Feature"/>.</summary>
    public string? Feature { get; set; }

    /// <summary>Gets or sets the basis.</summary>
    public LegalBasis? Basis { get; set; }

    /// <summary>Gets or sets the interest pursued, in words a visitor can read; it belongs to <see cref="LegalBasis.LegitimateInterests"/>.</summary>
    public string? Interest { get; set; }
}
