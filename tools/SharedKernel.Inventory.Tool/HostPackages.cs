using System.Diagnostics;
using SharedKernel.ConfigurationFiles;
using SharedKernel.Packages;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool;

/// <summary>Plans and applies the native package prerequisites for the Compose deployment provider.</summary>
internal static class HostPackages
{
    private static readonly PackageSet Runtime = PackageSet.Create([
        new PackageRequirement(PackageName.Create("docker.io").Value),
        new PackageRequirement(PackageName.Create("docker-compose-v2").Value),
    ]).Value;

    /// <summary>Reads the target dpkg database without invoking a privileged runner.</summary>
    internal static async Task<Result<IReadOnlyList<PackageChange>>> Plan(IProcessRunner observer, CancellationToken cancellationToken) =>
        await new AptBootstrap(observer, observer).Plan(Runtime, cancellationToken).ConfigureAwait(false);

    /// <summary>Applies missing packages from native repositories or a controller-reviewed lock and a target archive directory.</summary>
    internal static async Task<Result> Apply(IProcessRunner observer, IProcessRunner privileged, string? aptLockFile, string? guestArchiveDirectory, CancellationToken cancellationToken)
    {
        if (aptLockFile is null && guestArchiveDirectory is null)
        {
            return await new AptBootstrap(observer, privileged).Apply(Runtime, cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        if (string.IsNullOrWhiteSpace(aptLockFile) || string.IsNullOrWhiteSpace(guestArchiveDirectory) || guestArchiveDirectory[0] != '/'
            || guestArchiveDirectory.Split('/').Skip(1).Any(static s => s is "" or "." or ".." || s.Any(char.IsControl)))
        {
            return Result.Error("Offline runtime packages require both --apt-lock and an absolute --guest-archive-directory.");
        }

        HostPackageLock document;
        try
        {
            var full = Path.GetFullPath(aptLockFile);
            var root = Path.GetPathRoot(full)!;
            var relative = Path.GetRelativePath(root, full).Replace(Path.DirectorySeparatorChar, '/');
            document = await JsonConfigurationFile.Read(root, relative, HostPackageJsonContext.Default.HostPackageLock, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return Result.Error("The apt lock could not be read. " + error.Message);
        }

        var bundle = ReadBundle(document, guestArchiveDirectory);
        if (bundle.IsFailure)
        {
            return bundle.ToResult();
        }

        var target = await CheckTarget(observer, document, cancellationToken).ConfigureAwait(false);
        return target.IsSuccess ? await new AptBootstrap(observer, privileged).Apply(Runtime, bundle.Value, cancellationToken).ConfigureAwait(false) : target;
    }

    private static Result<AptBundle> ReadBundle(HostPackageLock document, string directory)
    {
        if (document.SchemaVersion != 1 || document.Distribution != "ubuntu" || !ValidId(document.Suite) || !ValidId(document.Architecture)
            || !document.Packages.Order(StringComparer.Ordinal).SequenceEqual(Runtime.Requirements.Select(static p => p.Name.Value), StringComparer.Ordinal))
        {
            return Result.Error<AptBundle>("The apt lock requires schemaVersion 1, an Ubuntu suite and architecture, and exactly the Docker Engine and Compose runtime package names.");
        }

        List<AptArchive> archives = [];
        HashSet<string> files = new(StringComparer.Ordinal);
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (var item in document.Archives)
        {
            if (item is null || item.Architecture != "all" && item.Architecture != document.Architecture || !ValidFileName(item.FileName)
                || !files.Add(item.FileName) || !names.Add(item.Name))
            {
                return Result.Error<AptBundle>("The apt lock requires distinct archive basenames and package names matching the declared architecture.");
            }

            var name = PackageName.Create(item.Name);
            var version = PackageVersion.Create(item.Version);
            if (name.IsFailure || version.IsFailure || !item.Checksum.StartsWith("sha256:", StringComparison.Ordinal))
            {
                return Result.Error<AptBundle>("Each apt archive must identify a native package and an exact version with a SHA-256 checksum.");
            }

            var pin = PackagePin.Create(version.Value, item.Checksum);
            if (pin.IsFailure)
            {
                return Result.Error<AptBundle>("The apt archive SHA-256 checksum is invalid.");
            }

            archives.Add(new AptArchive(item.FileName, name.Value, item.Architecture, pin.Value));
        }

        return document.Packages.All(names.Contains)
            ? Result.Ok(new AptBundle(directory, archives))
            : Result.Error<AptBundle>("The apt lock is missing an archive for a declared runtime package.");
    }

    private static bool ValidId(string text) => text.Length > 0 && text.All(static c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-');

    private static bool ValidFileName(string name) => name.Length is > 4 and <= 255 && char.IsAsciiLetterOrDigit(name[0]) && name.EndsWith(".deb", StringComparison.Ordinal)
        && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '+' or '-' or '_' or '%' or ':' or '~');

    private static async Task<Result> CheckTarget(IProcessRunner observer, HostPackageLock document, CancellationToken token)
    {
        var release = await ReadTarget(observer, "/usr/bin/cat", "/etc/os-release", token).ConfigureAwait(false);
        if (release.IsFailure)
        {
            return release.ToResult();
        }

        var fields = release.Value.Split('\n');
        if (!HasValue(fields, "ID", document.Distribution) || !HasValue(fields, "VERSION_CODENAME", document.Suite))
        {
            return Result.Error("The apt lock distribution and suite do not match the target operating system.");
        }

        var architecture = await ReadTarget(observer, "/usr/bin/dpkg", "--print-architecture", token).ConfigureAwait(false);
        return architecture.IsSuccess && architecture.Value.TrimEnd() == document.Architecture
            ? Result.Ok() : Result.Error("The apt lock architecture could not be confirmed on the target.");
    }

    private static bool HasValue(string[] fields, string key, string value) =>
        fields.Contains(key + "=" + value, StringComparer.Ordinal) || fields.Contains(key + "=\"" + value + "\"", StringComparer.Ordinal);

    private static async Task<Result<string>> ReadTarget(IProcessRunner observer, string tool, string argument, CancellationToken token)
    {
        var command = new ProcessStartInfo(tool) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        command.ArgumentList.Add(argument);
        try
        {
            var output = await observer.Run(command, null, token).ConfigureAwait(false);
            return output.ExitCode == 0 ? Result.Ok(output.StandardOutput) : Result.Error<string>("Could not read the target operating system or architecture.");
        }
        catch (Exception error) when (error is InvalidOperationException or TimeoutException or IOException)
        {
            return Result.Error<string>("Could not read the target operating system or architecture.");
        }
    }
}
