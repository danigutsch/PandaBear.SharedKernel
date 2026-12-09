using System.Diagnostics.CodeAnalysis;

namespace SharedKernel.InfrastructureInventory;

/// <summary>A primary DNS zone and the records owned by this site.</summary>
/// <param name="Name">The canonical zone name.</param>
/// <param name="Records">The records uniquely identified by owner name and type.</param>
/// <param name="AllowUnmanaged">Permitted externally managed records.</param>
public sealed record PrimaryDnsZone(string Name, IReadOnlyList<AuthoritativeDnsRecord> Records, IReadOnlyList<UnmanagedDnsRule> AllowUnmanaged)
{
    /// <summary>Normalizes an ASCII DNS owner for record identity and case-stable operator output.</summary>
    /// <param name="value">The zone, owner, service target or owner pattern.</param>
    /// <returns>Its lowercase spelling with a final dot removed.</returns>
    /// <exception cref="ArgumentNullException">The input is null.</exception>
    [SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The native declarations and Technitium report lowercase DNS names. ASCII DNS names round-trip in either case.")]
    public static string CanonicalName(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.TrimEnd('.').ToLowerInvariant();
    }
}
