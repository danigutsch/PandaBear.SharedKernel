using System.Globalization;
using SharedKernel.ConfigurationFiles;

namespace SharedKernel.Packages;

/// <summary>
/// The consumer policy in <c>.config/sharedkernel-packages.json</c>: the declared packages per package manager, the
/// optional minimum release age, and what <see cref="PackageSetup"/> prepares for the package managers. <see cref="Read"/> validates the whole file; errors name the file and the JSON path of
/// the problem.
/// </summary>
public sealed class PackagesConfiguration
{
    /// <summary>The configuration path relative to the repository root.</summary>
    public const string RelativePath = ".config/sharedkernel-packages.json";

    private PackagesConfiguration(
        DeclaredPackages packages, MinimumReleaseAge? minimumReleaseAge, PackageInstallationPolicy installation, PackageSetupDeclaration setup)
    {
        Setup = setup;
        Installation = installation;
        Packages = packages;
        MinimumReleaseAge = minimumReleaseAge;
    }

    /// <summary>Gets the declared packages, each with exactly one owning package manager.</summary>
    public DeclaredPackages Packages { get; }

    /// <summary>Gets the configured <c>minimumReleaseAgeDays</c>, or <see langword="null"/> when the file does not set it.</summary>
    public MinimumReleaseAge? MinimumReleaseAge { get; }

    /// <summary>Gets the configured <c>installation</c> choices, or the defaults when the file sets none.</summary>
    public PackageInstallationPolicy Installation { get; }

    /// <summary>Gets the declared Nix release, or <see langword="null"/> when the file has no <c>nix</c> section.</summary>
    public NixDaemonDeclaration? Nix => Setup.Nix;

    /// <summary>Gets the sources, prerequisites, downloads, connections, mise tools, PowerShell modules, the use of Homebrew, the Nix release, and the setup commands, which <see cref="PackageSetup"/> installs.</summary>
    internal PackageSetupDeclaration Setup { get; }

    /// <summary>
    /// Reads and validates the configuration under <paramref name="root"/> without following symbolic links below it. The configuration decides
    /// what runs through <c>sudo</c>. Except on Windows, only the running account or root may therefore be able to change the file or a directory
    /// above it, up to the root of the file system. Above <paramref name="root"/> a sticky directory, such as <c>/tmp</c>, is accepted when the
    /// running account owns <paramref name="root"/>.
    /// </summary>
    /// <param name="root">
    /// The repository root directory. Except on Windows, its path must not lead through a symbolic link: resolve it once and pass the result to
    /// every read of a run and to <see cref="PackageSetupHost"/>, so all of them see the same repository.
    /// </param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The validated configuration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// Another account can change the file or a directory above it, a symbolic link is on the path, the file is missing, larger than 1 MiB, or not a valid configuration of
    /// version 1, a manager ID or an entry is invalid, a package has more than one owner, <c>minimumReleaseAgeDays</c> is outside 0 to 3650, or
    /// an optional section is invalid.
    /// </exception>
    /// <exception cref="IOException">The file or a directory cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    public static async Task<PackagesConfiguration> Read(string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        return Validate(Parse(await ReadContent(root, cancellationToken).ConfigureAwait(false)));
    }

    /// <summary>
    /// Reads and validates the configuration like <see cref="Read"/>, and checks on Windows too who can change it: there only the running account,
    /// the administrators, and the system may be able to change the file, its directory, and <paramref name="root"/>, and none of them may be a
    /// link. The directories above the root are not checked on Windows, because it lets every account create directories on a drive.
    /// </summary>
    /// <param name="root">The repository root directory, as for <see cref="Read"/>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The validated configuration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The configuration is refused as in <see cref="Read"/>, or another account can change it on Windows.</exception>
    /// <exception cref="IOException">The file or a directory cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    public static async Task<PackagesConfiguration> ReadTrusted(string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        return Validate(Parse(await ReadContent(root, checksWindows: true, cancellationToken).ConfigureAwait(false)));
    }

    /// <summary>Reads the bytes of the configuration under the rule of <see cref="Read"/>.</summary>
    /// <exception cref="InvalidOperationException">Another account can change the file, a link is on the path, or the file is missing or larger than 1 MiB.</exception>
    /// <exception cref="IOException">The file or a directory cannot be read.</exception>
    internal static async Task<byte[]> ReadContent(string root, CancellationToken cancellationToken) =>
        await ReadContent(root, checksWindows: false, cancellationToken).ConfigureAwait(false);

    private static async Task<byte[]> ReadContent(string root, bool checksWindows, CancellationToken cancellationToken) =>
        await RepositoryFile.ReadConfiguration(root, RelativePath, RepositoryFile.Elevated, checksWindows, cancellationToken).ConfigureAwait(false);

    /// <summary>Parses the bytes of the configuration.</summary>
    /// <exception cref="InvalidOperationException">The content is not strict JSON of the expected shape.</exception>
    internal static PackagesConfigurationDocument Parse(byte[] content) =>
        JsonConfigurationFile.Parse(content, RelativePath, PackagesConfigurationJsonContext.Default.PackagesConfigurationDocument);

    /// <summary>Validates the complete package declaration and its release policy.</summary>
    /// <exception cref="InvalidOperationException">A required field, package entry, ownership or policy setting is invalid.</exception>
    internal static PackagesConfiguration Validate(PackagesConfigurationDocument document)
    {
        if (document.Version != 1)
        {
            throw Invalid("$.version must be 1.");
        }

        MinimumReleaseAge? minimumAge = null;
        if (document.MinimumReleaseAgeDays is { } days)
        {
            var age = MinimumReleaseAge.FromDays(days);
            minimumAge = age.IsSuccess ? age.Value : throw Invalid($"$.minimumReleaseAgeDays must be from 0 to {MinimumReleaseAge.MaxDays}.");
        }

        Dictionary<PackageManagerKind, IReadOnlyList<PackageRequirement>> declared = [];
        foreach (var (id, entries) in document.Packages)
        {
            if (!PackageManagers.TryParse(id, out var manager))
            {
                throw Invalid($"$.packages.{id} is not a known package manager; the managers are: {string.Join(", ", PackageManagers.Ids)}.");
            }

            // WORKAROUND: RespectNullableAnnotations does not cover dictionary values or array elements.
            if (entries is null)
            {
                throw Invalid($"$.packages.{id} must be a list of package names, not null.");
            }

            List<PackageRequirement> requirements = [];
            for (var index = 0; index < entries.Length; index++)
            {
                requirements.Add(ParseEntry(id, index, entries[index]));
            }

            declared[manager.Value] = requirements;
        }

        var result = DeclaredPackages.Create(declared);
        if (result.IsFailure)
        {
            var messages = result.ErrorDetails?.ValidationErrors?.Values.SelectMany(static v => v) ?? [];
            throw Invalid("$.packages gives a package more than one owner:" + string.Concat(messages.Select(static m => "\n- " + m)));
        }

        return new PackagesConfiguration(result.Value, minimumAge, ParseInstallation(document.Installation), PackageSetupParser.Parse(document, result.Value));
    }

    private static PackageInstallationPolicy ParseInstallation(PackageInstallationDocument? document)
    {
        if (document is null)
        {
            return PackageInstallationPolicy.Default;
        }

        if (document.Npm is not (null or "npm" or "mise"))
        {
            throw Invalid("$.installation.npm must be \"npm\" or \"mise\".");
        }

        var remote = document.FlatpakRemote ?? PackageInstallationPolicy.DefaultFlatpakRemote;
        if (!PackageInstallationPolicy.ValidRemote(remote))
        {
            throw Invalid("$.installation.flatpakRemote must be a Flatpak remote name.");
        }

        var lean = (document.AptWithoutRecommends ?? []).Select(static (entry, index) =>
        {
            // WHY: RespectNullableAnnotations does not cover array elements.
            var name = PackageName.Create(entry);
            return name.IsSuccess
                ? name.Value
                : throw Invalid(string.Create(CultureInfo.InvariantCulture, $"$.installation.aptWithoutRecommends[{index}] must be a package name."));
        });
        return new PackageInstallationPolicy(document.Npm == "mise", remote, lean, PackageSetupParser.SearchPaths(document.SearchPaths));
    }

    private static PackageRequirement ParseEntry(string manager, int index, string? entry)
    {
        var path = string.Create(CultureInfo.InvariantCulture, $"$.packages.{manager}[{index}]");
        if (entry is null)
        {
            throw Invalid($"{path} must be a package name, not null.");
        }

        var separator = entry.IndexOf('=', StringComparison.Ordinal);
        var name = PackageName.Create(separator < 0 ? entry : entry[..separator]);
        if (!name.IsSuccess)
        {
            throw Invalid($"{path} must start with a valid package name.");
        }

        if (separator < 0)
        {
            return new PackageRequirement(name.Value);
        }

        if (manager == PackageManagers.Id(PackageManagerKind.Winget))
        {
            throw Invalid($"{path} must be a package identifier without a version, because WinGet reports no installed version that an exact requirement can be checked against.");
        }

        var version = PackageVersion.Create(entry[(separator + 1)..]);
        return version.IsSuccess ? new PackageRequirement(name.Value, version.Value) : throw Invalid($"{path} must have a valid version after '='.");
    }

    /// <summary>Creates the error for a problem, which starts with its JSON path.</summary>
    internal static InvalidOperationException Invalid(string message) => new($"{RelativePath}: {message}");
}
