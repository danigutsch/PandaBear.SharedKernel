using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace SharedKernel.Results;

/// <summary>
/// Reads the generated centralized error catalogs of assemblies.
/// </summary>
public static class ResultErrorCatalog
{
    /// <summary>
    /// Reads the entries of every error-catalog provider that the assemblies declare through
    /// <see cref="ResultErrorCatalogProviderAttribute"/>.
    /// </summary>
    /// <param name="assemblies">The assemblies whose generated catalogs are read.</param>
    /// <returns>
    /// The entries of all providers, ordered by <see cref="ResultErrorCatalogEntry.Identifier"/> using ordinal comparison;
    /// empty when no assembly declares a provider.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="assemblies"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="assemblies"/> contains a <see langword="null"/> element.</exception>
    /// <exception cref="InvalidOperationException">
    /// Thrown when two entries share an identifier, or when a declared provider type does not implement
    /// <see cref="IResultErrorCatalogProvider"/>.
    /// </exception>
    public static IReadOnlyList<ResultErrorCatalogEntry> Read(IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);

        var entries = new Dictionary<string, ResultErrorCatalogEntry>(StringComparer.Ordinal);

        foreach (var assembly in assemblies)
        {
            if (assembly is null)
            {
                throw new ArgumentException("The assembly sequence contains a null element.", nameof(assemblies));
            }

            foreach (var attribute in assembly.GetCustomAttributes<ResultErrorCatalogProviderAttribute>())
            {
                foreach (var entry in CreateProvider(attribute.ProviderType).Entries)
                {
                    if (!entries.TryAdd(entry.Identifier, entry))
                    {
                        throw new InvalidOperationException(
                            $"Duplicate error catalog identifier '{entry.Identifier}' was discovered while reading generated catalogs.");
                    }
                }
            }
        }

        return [.. entries.Values.OrderBy(static entry => entry.Identifier, StringComparer.Ordinal)];
    }

    private static IResultErrorCatalogProvider CreateProvider(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] Type providerType)
    {
        return Activator.CreateInstance(providerType) as IResultErrorCatalogProvider
            ?? throw new InvalidOperationException(
                $"Error catalog provider type '{providerType.FullName}' does not implement {nameof(IResultErrorCatalogProvider)}.");
    }
}
