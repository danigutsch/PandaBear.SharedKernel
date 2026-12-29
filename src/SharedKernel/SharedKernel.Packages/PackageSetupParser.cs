using System.Text.RegularExpressions;
using SharedKernel.IO;
using static SharedKernel.Packages.SetupRules;

namespace SharedKernel.Packages;

/// <summary>Validates the sources, prerequisites, downloads, connections, mise tools, PowerShell modules, the use of Homebrew, the Nix release, and the setup commands. Each message starts with the JSON path of the problem.</summary>
internal static partial class PackageSetupParser
{
    /// <summary>Returns the validated sections of <paramref name="document"/>.</summary>
    /// <param name="document">The configuration as read.</param>
    /// <param name="packages">The declared packages, which every download must satisfy one of.</param>
    /// <exception cref="InvalidOperationException">An entry is invalid or repeated.</exception>
    public static PackageSetupDeclaration Parse(PackagesConfigurationDocument document, DeclaredPackages packages) => new(
        [.. Each("$.sources.apt", document.Sources?.Apt, CheckAptSource, static source => source.Name).Select(static source => source with { Uri = Normalize(source.Uri) })],
        [.. Each("$.sources.flatpak", document.Sources?.Flatpak, CheckRemote, static remote => remote.Name).Select(static remote => remote with
        {
            Url = Normalize(remote.Url),
            RepositoryUrl = remote.RepositoryUrl is { } repository ? Normalize(repository) : null,
        })],
        [.. Each("$.prerequisites.apt", document.Prerequisites?.Apt, CheckPrerequisite, static name => name).Select(Prerequisite)],
        [.. Each("$.downloads.apt", document.Downloads?.Apt, (path, download) => CheckDownload(path, download, packages),
            static download => $"{download.Name}={download.Version} for {download.Architecture}").Select(static download => download with { Url = Normalize(download.Url) })],
        Each("$.snapConnections", document.SnapConnections, CheckConnection, static connection => $"{connection.PlugReference} {connection.Slot}"),
        Each("$.mise.tools", document.Mise?.Tools, CheckTool, static tool => tool.Name),
        CheckHomebrew(document.Brew, packages.For(PackageManagerKind.Brew)),
        Each("$.powershellModules", document.PowershellModules, CheckModule, static module => module.Name.ToUpperInvariant()),
        NixDeclarationParser.Parse(document.Nix))
    {
        Commands = SetupCommandParser.Parse(document.Setup),
    };

    /// <summary>Returns the directories of <c>installation.searchPaths</c> after checking them.</summary>
    /// <exception cref="InvalidOperationException">A directory is not a relative path below the home directory.</exception>
    public static IReadOnlyList<string> SearchPaths(string[]? directories) => Each(
        "$.installation.searchPaths",
        directories,
        static (path, directory) => Require(
            PackageInstallationPolicy.ValidSearchPath(directory), path,
            "must be a path relative to the home directory, with '/' separators and without empty, '.', or '..' segments."),
        static directory => directory);

    private static void CheckAptSource(string path, AptSource source)
    {
        RequireIdentifier($"{path}.name", source.Name);
        Require(
            RepositoryPath.IsValid(source.KeyFile) && !source.KeyFile.Any(char.IsControl)
            && (source.KeyFile.EndsWith(".asc", StringComparison.Ordinal) || source.KeyFile.EndsWith(".gpg", StringComparison.Ordinal)),
            $"{path}.keyFile", "must be a repository-relative path that ends in .asc or .gpg.");
        RequireDigest($"{path}.keySha256", source.KeySha256);
        RequirePlainAddress($"{path}.uri", source.Uri);
        Require(source.NeedsCodename || ValidIdentifier(source.Suite), $"{path}.suite", $"must be {AptSource.Codename}, or {IdentifierRule}.");
        Require(source.Components.Length > 0, $"{path}.components", "must name at least one component.");
        Each($"{path}.components", source.Components, RequireIdentifier, static component => component);
        Require(source.Architectures is not { Length: 0 }, $"{path}.architectures", "must name at least one architecture when it is present.");
        Each($"{path}.architectures", source.Architectures, static (entry, architecture) => RequireArchitecture(entry, architecture), static architecture => architecture);
    }

    private static void CheckRemote(string path, FlatpakRemote remote)
    {
        Require(PackageInstallationPolicy.ValidRemote(remote.Name), $"{path}.name", "must be a Flatpak remote name.");
        RequirePlainAddress($"{path}.url", remote.Url);
        Require(remote.Url.EndsWith(".flatpakrepo", StringComparison.Ordinal), $"{path}.url", "must be the address of a .flatpakrepo file.");
        if (remote.RepositoryUrl is { } repository)
        {
            RequirePlainAddress($"{path}.repositoryUrl", repository);
        }

        if (remote.Sha256 is { } sha256)
        {
            RequireDigest($"{path}.sha256", sha256);
        }
    }

    private static void CheckPrerequisite(string path, string name) => Require(
        PackageName.Create(name).IsSuccess
        && SystemPackageInstaller.Classify(PackageManagerKind.Apt, new PackageChange(PackageChangeKind.Install, Prerequisite(name))) == PackageChangePrivilege.Elevated,
        path, "must be an apt package name without a version.");

    private static PackageRequirement Prerequisite(string name) => new(PackageName.Create(name).Value);

    private static void CheckDownload(string path, AptDownload download, DeclaredPackages packages)
    {
        Require(AptBootstrap.ValidName(download.Name), $"{path}.name", "must be a Debian package name.");
        Require(AptBootstrap.ValidVersion(download.Version), $"{path}.version", "must be a Debian package version.");
        RequireArchitecture($"{path}.architecture", download.Architecture, "all");
        RequireAddress($"{path}.url", download.Url);
        RequireDigest($"{path}.sha256", download.Sha256);
        Require(
            packages.For(PackageManagerKind.Apt).Any(package => package.Name.Value == download.Name && package.Version?.Value == download.Version),
            path, $"must match an entry {download.Name}={download.Version} of $.packages.apt.");
    }

    private static void CheckConnection(string path, SnapConnection connection)
    {
        Require(ValidSnapName(connection.Snap), $"{path}.snap", "must be a snap name of at most 100 characters.");
        Require(ValidSnapName(connection.Plug), $"{path}.plug", "must be a plug name of at most 100 characters without its snap.");
        Require(
            connection.Slot is null || connection.Slot.Split(':') is [var snap, var slot] && (snap.Length == 0 || ValidSnapName(snap)) && ValidSnapName(slot),
            $"{path}.slot", "must be snap:slot, or :slot for a slot of the system, with names of at most 100 characters.");
    }

    private static bool ValidSnapName(string name) => name.Length <= MaxIdentifierLength && SnapName().IsMatch(name);

    private static void CheckTool(string path, MiseTool tool)
    {
        Require(
            tool.Name.Length <= MaxIdentifierLength && MiseToolName().IsMatch(tool.Name), $"{path}.name",
            "must be a mise tool name of at most 100 characters without a backend, such as node.");
        Require(
            tool.Version.Length <= PackageVersion.MaxLength && MiseToolVersion().IsMatch(tool.Version), $"{path}.version",
            "must be a version of at most 128 characters that starts with a digit, such as 24 or 24.1.0.");
    }

    private static void CheckModule(string path, PowerShellModule module)
    {
        RequireIdentifier($"{path}.name", module.Name);
        RequireIdentifier($"{path}.repository", module.Repository);
        Require(
            module.MinimumVersion.Length <= PackageVersion.MaxLength && ModuleVersion().IsMatch(module.MinimumVersion) && PowerShellModuleSetup.ParseVersion(module.MinimumVersion) is not null,
            $"{path}.minimumVersion", "must be a version of two to four numbers and at most 128 characters, such as 5.7.1.");
    }

    private static HomebrewDocument? CheckHomebrew(HomebrewDocument? homebrew, IReadOnlyList<PackageRequirement> declared)
    {
        if (homebrew is null)
        {
            return null;
        }

        Require(
            homebrew.Prefix is null or HomebrewProgram.Native || HomebrewPrefix().IsMatch(homebrew.Prefix), "$.brew.prefix",
            "must be \"native\" or an absolute path of letters, digits, '.', '_', and '-' without '.' or '..' segments.");
        Each("$.brew.forbidden", homebrew.Forbidden, RequireHomebrewName, static name => name);
        Each("$.brew.casks", homebrew.Casks, (path, name) =>
        {
            RequireHomebrewName(path, name);
            Require(declared.Any(package => package.Name.Value == name), path, "must be an entry of $.packages.brew.");
        }, static name => name);
        CheckHomebrewOwners(homebrew);
        return homebrew;
    }

    private static void CheckHomebrewOwners(HomebrewDocument homebrew)
    {
        const string rule = "must be an account name of at most 64 ASCII letters, digits, '_', and '-' that starts with a letter or '_'.";
        Require(homebrew.ServiceOwner is null || AccountName().IsMatch(homebrew.ServiceOwner), "$.brew.serviceOwner", rule);
        Require(homebrew.ExcludedOwner is null || AccountName().IsMatch(homebrew.ExcludedOwner), "$.brew.excludedOwner", rule);
        if (homebrew.ServiceOwner is null)
        {
            return;
        }

        Require(homebrew.ExcludedOwner is null, "$.brew.excludedOwner", "cannot be combined with $.brew.serviceOwner.");
        Require(homebrew.Casks is null or [], "$.brew.casks", "must be empty with $.brew.serviceOwner, which installs formulae only.");
        Require(!homebrew.AllowSudo, "$.brew.allowSudo", "must be false with $.brew.serviceOwner.");
    }

    private static void RequireHomebrewName(string path, string name) => Require(name.Length <= PackageName.MaxLength && SystemPackageInstaller.ValidHomebrewName(name), path, "must be a Homebrew name.");

    [GeneratedRegex(@"\A[0-9]+(?:\.[0-9]+){1,3}\z")]
    private static partial Regex ModuleVersion();

    [GeneratedRegex(@"\A(?:/(?!\.\.?(?:/|\z))[A-Za-z0-9._-]+)+\z")]
    private static partial Regex HomebrewPrefix();

    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_-]{0,63}\z")]
    private static partial Regex AccountName();

    [GeneratedRegex(@"\A[a-z0-9](?:-?[a-z0-9])*\z")]
    private static partial Regex SnapName();

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9_-]*\z")]
    private static partial Regex MiseToolName();

    [GeneratedRegex(@"\A[0-9][0-9A-Za-z]*(?:[.+-][0-9A-Za-z]+)*\z")]
    private static partial Regex MiseToolVersion();
}
