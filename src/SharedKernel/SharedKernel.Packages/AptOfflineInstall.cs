using System.Globalization;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Verifies a private archive snapshot before offering it to the native apt resolver.</summary>
internal static class AptOfflineInstall
{
    /// <summary>Installs from the declared target directory.</summary>
    /// <param name="runner">Runs the privileged programs.</param>
    /// <param name="changes">The packages to install.</param>
    /// <param name="bundle">The staged archives.</param>
    /// <param name="isolated">Whether apt sees only the archives; otherwise dependencies come from the configured apt sources.</param>
    /// <param name="token">Cancels the installation.</param>
    public static async Task<Result> Run(IProcessRunner runner, PackageRequirement[] changes, AptBundle bundle, bool isolated, CancellationToken token)
    {
        if (!ValidBundle(bundle))
        {
            return Result.Error("The offline apt lock requires distinct native package names and safe .deb file names in an absolute target directory.");
        }

        var locked = bundle.Archives.ToDictionary(static archive => archive.Name);
        List<string> selectors = [];
        foreach (var requirement in changes)
        {
            if (!locked.TryGetValue(requirement.Name, out var archive) || requirement.Version is not null && requirement.Version != archive.Pin.Version
                || requirement.Pin is not null && requirement.Pin != archive.Pin)
            {
                return Result.Error("The offline lock does not contain the declared package at the required version and checksum.");
            }

            selectors.Add(requirement.Name.Value + "=" + archive.Pin.Version.Value);
        }

        var architecture = await AptBootstrap.Command(runner, "dpkg", ["--print-architecture"], token).ConfigureAwait(false);
        if (architecture.IsFailure || bundle.Archives.Any(a => a.Architecture != "all" && a.Architecture != architecture.Value.TrimEnd()))
        {
            return Result.Error("The offline package lock does not match the target architecture.");
        }

        return await AptPrivateDirectory.Run(runner, async (directory, ct) => await VerifyAndInstall(runner, bundle, directory, isolated ? selectors : null, ct).ConfigureAwait(false), token).ConfigureAwait(false);
    }

    private static bool ValidBundle(AptBundle bundle)
    {
        if (bundle.Directory.Length == 0 || bundle.Directory[0] != '/' || bundle.Directory.Split('/').Skip(1).Any(static part => part is "" or "." or ".." || part.Any(char.IsControl)))
        {
            return false;
        }

        HashSet<string> files = new(StringComparer.Ordinal);
        HashSet<PackageName> packages = [];
        foreach (var archive in bundle.Archives)
        {
            if (archive is null || archive.Name is null || archive.Pin is null || archive.Architecture is null
                || !archive.Architecture.All(static c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')
                || !AptBootstrap.ValidName(archive.Name.Value) || !AptBootstrap.ValidVersion(archive.Pin.Version.Value)
                || !ValidFileName(archive.FileName)
                || !files.Add(archive.FileName) || !packages.Add(archive.Name))
            {
                return false;
            }
        }

        return files.Count > 0;
    }

    /// <summary>Recognizes a safe archive basename from a staged lock or the native download cache.</summary>
    public static bool ValidFileName(string name) => name is { Length: > 4 and <= 255 } && char.IsAsciiLetterOrDigit(name[0])
        && name.EndsWith(".deb", StringComparison.Ordinal) && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '+' or '-' or '_' or '%' or ':' or '~');

    private static async Task<Result> VerifyAndInstall(IProcessRunner runner, AptBundle bundle, string directory, List<string>? selectors, CancellationToken token)
    {
        var sources = bundle.Archives.Select(a => bundle.Directory + "/" + a.FileName).ToArray();
        if (!await AreRegularFiles(runner, sources, token).ConfigureAwait(false))
        {
            return Result.Error("Every staged apt archive must be a regular file.");
        }

        // WHY: Hash and install the same privileged snapshot even if a login account changes its staging directory.
        var copy = await AptBootstrap.Command(runner, "cp", ["--no-dereference", "--target-directory=" + directory, "--", .. sources], token).ConfigureAwait(false);
        if (copy.IsFailure)
        {
            return copy.ToResult();
        }

        var paths = bundle.Archives.Select(a => directory + "/" + a.FileName).ToArray();
        if (!await AreRegularFiles(runner, paths, token).ConfigureAwait(false))
        {
            return Result.Error("A staged archive changed type before verification.");
        }

        foreach (var archive in bundle.Archives)
        {
            var path = directory + "/" + archive.FileName;
            var digest = await AptBootstrap.Command(runner, archive.Pin.Checksum[..6] + "sum", ["--", path], token).ConfigureAwait(false);
            if (digest.IsFailure || digest.Value.TrimEnd('\n') != archive.Pin.Checksum[7..] + "  " + path)
            {
                return Result.Error("A staged apt archive failed its locked checksum.");
            }

            var metadata = await AptBootstrap.Command(runner, "dpkg-deb", ["--show", "--showformat=${Package}\\t${Version}\\t${Architecture}", path], token).ConfigureAwait(false);
            if (metadata.IsFailure || metadata.Value.TrimEnd('\n') != archive.Name.Value + "\t" + archive.Pin.Version.Value + "\t" + archive.Architecture)
            {
                return Result.Error("A staged apt archive does not match its locked package name, version and architecture.");
            }
        }

        return selectors is null
            ? await AptBootstrap.Install(runner, [], paths, token).ConfigureAwait(false)
            : await InstallSnapshot(runner, directory, paths, selectors, token).ConfigureAwait(false);
    }

    /// <summary>Exposes only the verified local archives to apt in an otherwise empty cache and source set.</summary>
    public static async Task<Result> InstallSnapshot(IProcessRunner runner, string directory, IReadOnlyList<string> paths, IReadOnlyList<string> selectors, CancellationToken token)
    {
        // WORKAROUND: Noble apt needs its local file acquisition step even for verified archives. Isolate all repository lists and caches.
        var empty = directory + "/sources";
        var parts = await AptBootstrap.Command(runner, "mkdir", ["--parents", "--", empty, directory + "/install-cache/partial"], token).ConfigureAwait(false);
        if (parts.IsFailure)
        {
            return parts.ToResult();
        }

        var sourceList = directory + "/sources.list";
        var list = await AptBootstrap.Command(runner, "touch", ["--", sourceList], token).ConfigureAwait(false);
        if (list.IsFailure)
        {
            return list.ToResult();
        }

        List<string> options = ["-o", "Dir::Etc::sourcelist=" + sourceList, "-o", "Dir::Etc::sourceparts=" + empty,
            "-o", "Dir::State::lists=" + empty, "-o", "Dir::Cache::pkgcache=", "-o", "Dir::Cache::srcpkgcache=", "-o", "Dir::Cache::archives=" + directory + "/install-cache"];
        foreach (var path in paths)
        {
            options.Add("--with-source");
            options.Add(path);
        }

        return await AptBootstrap.Install(runner, options, selectors, token).ConfigureAwait(false);
    }

    /// <summary>Reports whether every path is a regular file and not a link to one.</summary>
    public static async Task<bool> AreRegularFiles(IProcessRunner runner, string[] paths, CancellationToken token)
    {
        var modes = await AptBootstrap.Command(runner, "stat", ["--format=%f", "--", .. paths], token).ConfigureAwait(false);
        if (modes.IsFailure)
        {
            return false;
        }

        var values = modes.Value.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return values.Length == paths.Length && values.All(static mode => uint.TryParse(mode, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var bits) && (bits & 0xF000) == 0x8000);
    }
}
