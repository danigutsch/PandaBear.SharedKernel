using System.Globalization;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Verifies a private archive snapshot before offering it to the native apt resolver.</summary>
internal static class AptOfflineInstall
{
    private const string Prefix = "/var/tmp/apt-bootstrap.";

    /// <summary>Installs from the declared target directory without a network package source.</summary>
    internal static async Task<Result> Run(IProcessRunner runner, PackageRequirement[] changes, AptBundle bundle, CancellationToken token)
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

        var create = await AptBootstrap.Command(runner, "mktemp", ["--directory", "--", Prefix + "XXXXXXXXXX"], token).ConfigureAwait(false);
        if (create.IsFailure)
        {
            return create.ToResult();
        }

        var directory = create.Value.TrimEnd('\r', '\n');
        if (directory.Length != Prefix.Length + 10 || !directory.StartsWith(Prefix, StringComparison.Ordinal) || !directory[Prefix.Length..].All(char.IsAsciiLetterOrDigit))
        {
            return Result.Error("mktemp did not return the expected private target directory.");
        }

        Result result;
        Result<string> cleanup;
        try
        {
            result = await VerifyAndInstall(runner, bundle, directory, selectors, token).ConfigureAwait(false);
        }
        finally
        {
            cleanup = await AptBootstrap.Command(runner, "rm", ["--recursive", "--force", "--", directory], CancellationToken.None).ConfigureAwait(false);
        }

        return result.IsSuccess && cleanup.IsFailure ? cleanup.ToResult() : result;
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
                || archive.FileName is not { Length: > 4 and <= 255 } name || !char.IsAsciiLetterOrDigit(name[0]) || !name.EndsWith(".deb", StringComparison.Ordinal)
                || !name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '+' or '-' or '_' or '%' or ':' or '~')
                || !files.Add(name) || !packages.Add(archive.Name))
            {
                return false;
            }
        }

        return files.Count > 0;
    }

    private static async Task<Result> VerifyAndInstall(IProcessRunner runner, AptBundle bundle, string directory, List<string> selectors, CancellationToken token)
    {
        var sources = bundle.Archives.Select(a => bundle.Directory + "/" + a.FileName).ToArray();
        var mode = await AptBootstrap.Command(runner, "stat", ["--format=%f", "--", .. sources], token).ConfigureAwait(false);
        if (!RegularFiles(mode, sources.Length))
        {
            return Result.Error("Every staged apt archive must be a regular file.");
        }

        // Hash and install the same privileged snapshot even if a login account changes its staging directory.
        var copy = await AptBootstrap.Command(runner, "cp", ["--no-dereference", "--target-directory=" + directory, "--", .. sources], token).ConfigureAwait(false);
        if (copy.IsFailure)
        {
            return copy.ToResult();
        }

        var paths = bundle.Archives.Select(a => directory + "/" + a.FileName).ToArray();
        var copied = await AptBootstrap.Command(runner, "stat", ["--format=%f", "--", .. paths], token).ConfigureAwait(false);
        if (!RegularFiles(copied, paths.Length))
        {
            return Result.Error("A staged archive changed type before verification.");
        }

        // Noble apt needs its local file acquisition step even for verified archives. Isolate all repository lists and caches.
        var empty = directory + "/sources";
        var parts = await AptBootstrap.Command(runner, "mkdir", ["--", empty], token).ConfigureAwait(false);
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
            "-o", "Dir::State::lists=" + empty, "-o", "Dir::Cache::pkgcache=", "-o", "Dir::Cache::srcpkgcache="];
        foreach (var archive in bundle.Archives)
        {
            var path = directory + "/" + archive.FileName;
            var digest = await AptBootstrap.Command(runner, archive.Pin.Checksum[..6] + "sum", ["--", path], token).ConfigureAwait(false);
            if (digest.IsFailure || digest.Value.TrimEnd('\n') != archive.Pin.Checksum[7..] + "  " + path)
            {
                return Result.Error("An offline apt archive failed its locked checksum.");
            }

            var metadata = await AptBootstrap.Command(runner, "dpkg-deb", ["--show", "--showformat=${Package}\\t${Version}\\t${Architecture}", path], token).ConfigureAwait(false);
            if (metadata.IsFailure || metadata.Value.TrimEnd('\n') != archive.Name.Value + "\t" + archive.Pin.Version.Value + "\t" + archive.Architecture)
            {
                return Result.Error("An offline apt archive does not match its locked package name, version and architecture.");
            }

            options.Add("--with-source");
            options.Add(path);
        }

        return await AptBootstrap.Install(runner, options, selectors, token).ConfigureAwait(false);
    }

    private static bool RegularFiles(Result<string> modes, int expected)
    {
        if (modes.IsFailure)
        {
            return false;
        }

        var values = modes.Value.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return values.Length == expected && values.All(static mode => uint.TryParse(mode, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var bits) && (bits & 0xF000) == 0x8000);
    }
}
