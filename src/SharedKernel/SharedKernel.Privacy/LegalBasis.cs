namespace SharedKernel.Privacy;

/// <summary>The legal basis that the operator states for processing that needs no consent.</summary>
public enum LegalBasis
{
    /// <summary>The legitimate interests of the operator or of a third party.</summary>
    LegitimateInterests = 0,

    /// <summary>A contract with the visitor, or steps the visitor asked for before one.</summary>
    Contract = 1,

    /// <summary>A legal obligation of the operator.</summary>
    LegalObligation = 2,
}
