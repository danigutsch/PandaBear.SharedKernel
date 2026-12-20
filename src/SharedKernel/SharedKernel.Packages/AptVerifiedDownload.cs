using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Binds online checksum pins to the actual archives offered to the install transaction.</summary>
internal static class AptVerifiedDownload
{
    /// <summary>Downloads the authenticated dependency closure, verifies the declared pins, then installs the private snapshot.</summary>
    public static async Task<Result> Run(IProcessRunner runner, PackageRequirement[] changes, IReadOnlyList<string> selectors, CancellationToken token)
        => await AptPrivateDirectory.Run(runner, async (directory, ct) => await Download(runner, changes, selectors, directory, ct).ConfigureAwait(false), token).ConfigureAwait(false);

    private static async Task<Result> Download(IProcessRunner runner, PackageRequirement[] changes, IReadOnlyList<string> selectors, string directory, CancellationToken token)
    {
        var downloaded = await AptBootstrap.Install(runner, ["--download-only", "-o", "Dir::Cache::archives=" + directory], selectors, token).ConfigureAwait(false);
        if (downloaded.IsFailure)
        {
            return downloaded;
        }

        var entries = await AptBootstrap.Command(runner, "find", [directory, "-maxdepth", "1", "-type", "f", "-name", "*.deb", "-printf", "%f\\n"], token).ConfigureAwait(false);
        if (entries.IsFailure)
        {
            return entries.ToResult();
        }

        var native = await AptBootstrap.Command(runner, "dpkg", ["--print-architecture"], token).ConfigureAwait(false);
        if (native.IsFailure)
        {
            return native.ToResult();
        }

        var requirements = changes.ToDictionary(static r => r.Name.Value, StringComparer.Ordinal);
        HashSet<string> versions = new(StringComparer.Ordinal);
        List<string> paths = [];
        foreach (var file in entries.Value.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!AptOfflineInstall.ValidFileName(file))
            {
                return Result.Error("Apt downloaded an unexpected archive filename.");
            }

            var path = directory + "/" + file;
            var metadata = await AptBootstrap.Command(runner, "dpkg-deb", ["--show", "--showformat=${Package}\\t${Version}\\t${Architecture}", path], token).ConfigureAwait(false);
            if (metadata.IsFailure || metadata.Value.TrimEnd('\n').Split('\t') is not [var name, var version, var architecture]
                || !AptBootstrap.ValidName(name) || !AptBootstrap.ValidVersion(version) || architecture != "all" && architecture != native.Value.TrimEnd()
                || !versions.Add(name + "=" + version))
            {
                return Result.Error("Apt downloaded ambiguous or non-native archive metadata.");
            }

            if (requirements.TryGetValue(name, out var requirement) && requirement.Pin is { } pin)
            {
                var hash = await AptBootstrap.Command(runner, pin.Checksum[..6] + "sum", ["--", path], token).ConfigureAwait(false);
                if (pin.Version.Value != version || hash.IsFailure || hash.Value.TrimEnd('\n') != pin.Checksum[7..] + "  " + path)
                {
                    return Result.Error("A downloaded apt archive failed its declared version or checksum.");
                }
            }

            paths.Add(path);
        }

        if (selectors.Any(selector => !versions.Contains(selector)))
        {
            return Result.Error("Apt did not download every declared package at its selected version.");
        }

        return await AptOfflineInstall.InstallSnapshot(runner, directory, paths, selectors, token).ConfigureAwait(false);
    }
}
