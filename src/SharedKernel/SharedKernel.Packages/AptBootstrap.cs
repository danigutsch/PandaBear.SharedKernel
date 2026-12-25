using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Plans and explicitly installs declared packages on an Ubuntu host through caller-owned process boundaries.</summary>
public sealed class AptBootstrap
{
    private readonly IProcessRunner _observer;
    private readonly AptPackageReader _reader;
    private readonly IProcessRunner _privileged;

    /// <summary>Creates a bootstrap provider for one target host.</summary>
    /// <param name="observer">Runs read-only tools on the target.</param>
    /// <param name="privileged">Runs package administration tools with the target owner's authorization.</param>
    /// <exception cref="ArgumentNullException">An execution boundary is null.</exception>
    public AptBootstrap(IProcessRunner observer, IProcessRunner privileged)
    {
        ArgumentNullException.ThrowIfNull(privileged);
        _observer = observer;
        _reader = new AptPackageReader(observer, "/usr/bin/dpkg-query");
        _privileged = privileged;
    }

    /// <summary>Returns the differences from the target's dpkg database without changing the host.</summary>
    /// <param name="desired">Required native Debian package names and optional exact versions.</param>
    /// <param name="cancellationToken">Cancels observation.</param>
    /// <exception cref="ArgumentNullException">The declaration is null.</exception>
    public async Task<Result<IReadOnlyList<PackageChange>>> Plan(PackageSet desired, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(desired);
        if (desired.Requirements.Any(static r => !AptNativeNames.ValidDeclaration(r.Name.Value) || r.Version is not null && !ValidVersion(r.Version.Value)))
        {
            return Result.Error<IReadOnlyList<PackageChange>>("The apt declaration contains an invalid binary package name or version.");
        }

        var installed = await _reader.ListInstalled(cancellationToken).ConfigureAwait(false);
        return installed.IsSuccess
            ? await AptNativeNames.Plan(_observer, desired, installed.Value, cancellationToken).ConfigureAwait(false)
            : Result.Error<IReadOnlyList<PackageChange>>(installed.ErrorDetails!.Detail);
    }

    /// <summary>Installs the missing requirements in one apt transaction and independently reads back the result.</summary>
    /// <param name="desired">Required native packages.</param>
    /// <param name="bundle">An authenticated, caller-staged offline lock. Omitting it uses the host's configured apt repositories.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<Result> Apply(PackageSet desired, AptBundle? bundle = null, CancellationToken cancellationToken = default) => await Converge(
        desired,
        async (changes, token) => bundle is null
            ? await InstallOnline(changes, token).ConfigureAwait(false)
            : await AptOfflineInstall.Run(_privileged, changes, bundle, isolated: true, token).ConfigureAwait(false),
        cancellationToken).ConfigureAwait(false);

    /// <summary>Installs the missing requirements from verified files, as <see cref="Apply"/> does, with their dependencies from the configured apt sources.</summary>
    internal async Task<Result> ApplyFile(PackageSet desired, AptBundle bundle, CancellationToken cancellationToken) => await Converge(
        desired,
        async (changes, token) => await AptOfflineInstall.Run(_privileged, changes, bundle, isolated: false, token).ConfigureAwait(false),
        cancellationToken).ConfigureAwait(false);

    private async Task<Result> Converge(PackageSet desired, Func<PackageRequirement[], CancellationToken, Task<Result>> install, CancellationToken cancellationToken)
    {
        var before = await Plan(desired, cancellationToken).ConfigureAwait(false);
        if (before.IsFailure || before.Value.Count == 0)
        {
            return before.ToResult();
        }

        var changes = before.Value.Select(static c => AptNativeNames.Unqualified(c.Requirement)).ToArray();
        var result = await install(changes, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return result;
        }

        var after = await Plan(desired, cancellationToken).ConfigureAwait(false);
        return after.IsSuccess && after.Value.Count != 0 ? Result.Error("Apt exited successfully but the required packages are still missing or at a different version.") : after.ToResult();
    }

    /// <summary>Recognizes native binary package names without apt selectors.</summary>
    internal static bool ValidName(string value) => value.Length >= 2 && char.IsAsciiLetterOrDigit(value[0])
        && value.All(static c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '+' or '-');

    /// <summary>Recognizes version characters accepted in a native apt selector.</summary>
    internal static bool ValidVersion(string value) => value.Length > 0 && char.IsAsciiDigit(value[0])
        && value.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '+' or '~' or '-' or ':');

    /// <summary>Runs a guest tool with distinct arguments and records a bounded failure.</summary>
    internal static async Task<Result<string>> Command(IProcessRunner runner, string tool, IReadOnlyList<string> args, CancellationToken token)
    {
        var (output, failure) = await PackageReaderSupport.Run(runner, "/usr/bin/" + tool, tool, args, token).ConfigureAwait(false);
        return failure is null ? Result.Ok(output!.StandardOutput) : Result.Error<string>(failure);
    }

    /// <summary>Installs exact selectors in one noninteractive transaction without removals or recommended extras.</summary>
    internal static async Task<Result> Install(IProcessRunner runner, IReadOnlyList<string> options, IReadOnlyList<string> selectors, CancellationToken token)
    {
        var args = new List<string> { "DEBIAN_FRONTEND=noninteractive", "LC_ALL=C", "/usr/bin/apt-get", "--assume-yes", "--no-install-recommends", "--no-remove" };
        args.AddRange(options);
        args.Add("install");
        args.AddRange(selectors);
        var installation = await Command(runner, "env", args, token).ConfigureAwait(false);
        return installation.ToResult();
    }

    private async Task<Result> InstallOnline(PackageRequirement[] changes, CancellationToken token)
    {
        var update = await Command(_privileged, "apt-get", ["--error-on=any", "update"], token).ConfigureAwait(false);
        if (update.IsFailure)
        {
            return update.ToResult();
        }

        List<string> selectors = [];
        foreach (var requirement in changes)
        {
            var show = await Command(_privileged, "apt-cache", ["--no-all-versions", "show", requirement.ToString()], token).ConfigureAwait(false);
            if (show.IsFailure)
            {
                return show.ToResult();
            }

            var records = show.Value.TrimEnd().Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
            var versions = new HashSet<string>(StringComparer.Ordinal);
            foreach (var stanza in records)
            {
                var fields = stanza.Split('\n');
                var version = fields.FirstOrDefault(static s => s.StartsWith("Version: ", StringComparison.Ordinal))?[9..];
                if (!fields.Contains("Package: " + requirement.Name.Value, StringComparer.Ordinal) || version is null || !ValidVersion(version)
                    || requirement.Version is not null && requirement.Version.Value != version
                    || requirement.Pin is { } pin && !fields.Contains(pin.Checksum[..6].ToUpperInvariant() + ": " + pin.Checksum[7..], StringComparer.OrdinalIgnoreCase))
                {
                    return Result.Error("The apt repository candidate does not match the declared package identity or checksum.");
                }

                versions.Add(version);
            }

            if (versions.Count != 1)
            {
                return Result.Error("The apt repository did not provide one exact candidate for the declared package.");
            }

            selectors.Add(requirement.Name.Value + "=" + versions.Single());
        }

        return changes.Any(static requirement => requirement.Pin is not null)
            ? await AptVerifiedDownload.Run(_privileged, changes, selectors, token).ConfigureAwait(false)
            : await Install(_privileged, [], selectors, token).ConfigureAwait(false);
    }
}
