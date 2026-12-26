namespace SharedKernel.Workstation;

/// <summary>The timeouts of the active Windows power scheme on mains power.</summary>
/// <param name="standbySeconds">After how many idle seconds the host sleeps; 0 means never.</param>
/// <param name="hibernateSeconds">After how many idle seconds the host hibernates; 0 means never.</param>
/// <param name="markerKey">
/// The key below <c>HKEY_LOCAL_MACHINE</c> that records written settings that Windows has not activated yet, such as
/// <c>SOFTWARE\Example\PendingPowerActivation</c>. Only this step uses it.
/// </param>
/// <exception cref="ArgumentNullException"><paramref name="markerKey"/> is <see langword="null"/>.</exception>
public sealed class AcPowerDeclaration(uint standbySeconds, uint hibernateSeconds, string markerKey)
{
    /// <summary>Gets after how many idle seconds the host sleeps; 0 means never.</summary>
    public uint StandbySeconds { get; } = standbySeconds;

    /// <summary>Gets after how many idle seconds the host hibernates; 0 means never.</summary>
    public uint HibernateSeconds { get; } = hibernateSeconds;

    /// <summary>Gets the key below <c>HKEY_LOCAL_MACHINE</c> that records settings that await their activation.</summary>
    public string MarkerKey { get; } = markerKey ?? throw new ArgumentNullException(nameof(markerKey));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => IsMarkerKey(MarkerKey)
        ? null
        : @"markerKey must be a key of its own below HKEY_LOCAL_MACHINE, such as SOFTWARE\Example\PendingPowerActivation.";

    /// <summary>Reports whether a value is a key with a vendor and a name below <c>SOFTWARE</c>.</summary>
    internal static bool IsMarkerKey(string value) =>
        value.Split('\\') is [var hive, _, _, ..] segments
        && hive.Equals("SOFTWARE", StringComparison.OrdinalIgnoreCase)
        && segments.All(DeclarationRules.IsText);
}
