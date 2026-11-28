namespace SharedKernel.Results;

/// <summary>
/// Provides the generated centralized error-catalog entries of one assembly.
/// </summary>
/// <remarks>
/// The error-catalog generator implements this interface on the provider type that
/// <see cref="ResultErrorCatalogProviderAttribute"/> names. Read the catalogs with
/// <see cref="ResultErrorCatalog.Read"/>.
/// </remarks>
public interface IResultErrorCatalogProvider
{
    /// <summary>
    /// Gets the generated error-catalog entries of the assembly.
    /// </summary>
    IReadOnlyList<ResultErrorCatalogEntry> Entries { get; }
}
