namespace SharedKernel.Packages;

/// <summary>How a consumer wants declared packages installed; the optional <c>installation</c> section of the declaration.</summary>
public sealed class PackageInstallationPolicy
{
    /// <summary>Creates a policy.</summary>
    /// <param name="npmThroughMise">Whether npm is the one that the active mise installation selects.</param>
    /// <param name="flatpakRemote">The configured system Flatpak remote that applications are installed from.</param>
    /// <param name="aptWithoutRecommends">The apt packages that are installed without their recommended packages.</param>
    /// <exception cref="ArgumentNullException"><paramref name="flatpakRemote"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="flatpakRemote"/> is not a remote name.</exception>
    public PackageInstallationPolicy(bool npmThroughMise = false, string flatpakRemote = DefaultFlatpakRemote, IEnumerable<PackageName>? aptWithoutRecommends = null)
    {
        ArgumentNullException.ThrowIfNull(flatpakRemote);
        if (!ValidRemote(flatpakRemote))
        {
            throw new ArgumentException("A Flatpak remote name starts with a letter or digit and holds letters, digits, '.', '_' and '-'.", nameof(flatpakRemote));
        }

        NpmThroughMise = npmThroughMise;
        FlatpakRemote = flatpakRemote;
        AptWithoutRecommends = Array.AsReadOnly(aptWithoutRecommends?.ToArray() ?? []);
    }

    /// <summary>The Flatpak remote used when the declaration names none.</summary>
    internal const string DefaultFlatpakRemote = "flathub";

    /// <summary>Gets the policy of a declaration without an <c>installation</c> section.</summary>
    public static PackageInstallationPolicy Default { get; } = new();

    /// <summary>Gets whether npm is the one that the active mise installation selects.</summary>
    public bool NpmThroughMise { get; }

    /// <summary>Gets the system Flatpak remote that applications are installed from.</summary>
    public string FlatpakRemote { get; }

    /// <summary>Gets the apt packages that are installed without their recommended packages.</summary>
    public IReadOnlyList<PackageName> AptWithoutRecommends { get; }

    /// <summary>Whether <paramref name="value"/> can be passed to flatpak as a remote name and never as an option.</summary>
    internal static bool ValidRemote(string value) => value.Length > 0 && char.IsAsciiLetterOrDigit(value[0])
        && value.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');
}
