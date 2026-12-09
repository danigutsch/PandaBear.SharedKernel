namespace SharedKernel.Domain.Analyzers;

/// <summary>
/// Exposes the public diagnostic identifiers for SharedKernel domain-model analyzers.
/// </summary>
public static class DomainDiagnosticIds
{
    /// <summary>
    /// Diagnostic emitted when a domain-model property exposes a non-private, non-init setter.
    /// </summary>
    public const string NonPrivateSetter = "SKDOM001";

    /// <summary>
    /// Diagnostic emitted when a domain-model property exposes a mutable collection outside its assembly.
    /// </summary>
    public const string MutableCollectionExposure = "SKDOM002";

    /// <summary>
    /// Diagnostic emitted when domain code reads the ambient clock instead of an injected time source.
    /// </summary>
    public const string AmbientClock = "SKDOM003";

    /// <summary>
    /// Diagnostic emitted when a static class that only creates results does not end with <c>Errors</c>.
    /// </summary>
    public const string ErrorClassSuffix = "SKDOM004";
}
