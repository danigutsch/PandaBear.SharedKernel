namespace SharedKernel.Packages.Tool;

/// <summary>What <c>updates</c> and <c>review</c> were asked to check.</summary>
/// <param name="Access">Whether the network is allowed.</param>
/// <param name="MinimumAgeDays">The release-age override, or <see langword="null"/> for the configured age.</param>
/// <param name="IncludePinned">Whether packages that are pinned to an exact version are checked too.</param>
/// <param name="Manager">The only package manager to look at, or <see langword="null"/> for all of them.</param>
internal sealed record UpdatesOptions(NetworkAccess Access, int? MinimumAgeDays, bool IncludePinned = false, PackageManagerKind? Manager = null)
{
    /// <summary>Returns the declared packages to look at.</summary>
    public DeclaredPackages Select(DeclaredPackages declared) => Manager is { } manager ? declared.Only(manager) : declared;
}
