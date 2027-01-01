namespace SharedKernel.Packages;

/// <summary>What a check for updates or a review covers.</summary>
/// <param name="Access">Whether the network is allowed.</param>
/// <param name="MinimumAgeDays">The release-age override, or <see langword="null"/> for the configured age.</param>
/// <param name="IncludePinned">Whether packages that are pinned to an exact version are checked too.</param>
/// <param name="Manager">The only package manager to look at, or <see langword="null"/> for all of them.</param>
public sealed record PackageCheckOptions(NetworkAccess Access, int? MinimumAgeDays, bool IncludePinned = false, PackageManagerKind? Manager = null)
{
    /// <summary>Returns the declared packages to look at.</summary>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public DeclaredPackages Select(DeclaredPackages declared)
    {
        ArgumentNullException.ThrowIfNull(declared);
        return Manager is { } manager ? declared.Only(manager) : declared;
    }
}
