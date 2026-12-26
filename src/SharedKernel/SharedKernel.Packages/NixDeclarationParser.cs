using System.Text.RegularExpressions;
using SharedKernel.IO;
using static SharedKernel.Packages.SetupRules;

namespace SharedKernel.Packages;

/// <summary>Validates the <c>nix</c> section. Each message starts with the JSON path of the problem.</summary>
internal static partial class NixDeclarationParser
{
    /// <summary>Returns the validated section, or <see langword="null"/> when there is none.</summary>
    /// <exception cref="InvalidOperationException">A value is invalid or repeated.</exception>
    public static NixDaemonDeclaration? Parse(NixDocument? document)
    {
        if (document is null)
        {
            return null;
        }

        Require(ReleaseNumber().IsMatch(document.Release), "$.nix.release", "must be a release of three numbers without leading zeros, such as 2.30.0.");
        RequireDigest("$.nix.archiveSha256", document.ArchiveSha256);
        RequireDigest("$.nix.installerSha256", document.InstallerSha256);
        Each("$.nix.experimentalFeatures", document.ExperimentalFeatures, static (path, feature) => Require(
            feature.Length <= MaxIdentifierLength && FeatureName().IsMatch(feature), path,
            "must be the name of a Nix feature of at most 100 characters, such as nix-command."), static feature => feature);
        if (document.StateName is { } state)
        {
            RequireIdentifier("$.nix.stateName", state);
        }

        Require(
            document.ArchiveDirectory is null || RepositoryPath.IsValid(document.ArchiveDirectory) && !document.ArchiveDirectory.Any(char.IsControl),
            "$.nix.archiveDirectory", "must be a repository-relative path with '/' separators and without empty, '.', or '..' segments.");
        return new NixDaemonDeclaration(document);
    }

    [GeneratedRegex(@"\A(?:0|[1-9][0-9]{0,4})(?:\.(?:0|[1-9][0-9]{0,4})){2}\z")]
    private static partial Regex ReleaseNumber();

    [GeneratedRegex(@"\A[a-z0-9]+(?:-[a-z0-9]+)*\z")]
    private static partial Regex FeatureName();
}
