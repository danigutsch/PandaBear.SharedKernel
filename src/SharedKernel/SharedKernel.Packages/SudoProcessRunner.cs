using System.Diagnostics;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>
/// Runs each program through <c>sudo</c> from its fixed system path with a fixed environment, so neither <c>PATH</c> nor another
/// variable of the caller selects or changes what runs elevated.
/// </summary>
/// <param name="inner">Runs <c>sudo</c>. It must be the runner of the host itself, never one that replaces programs.</param>
internal sealed class SudoProcessRunner(IProcessRunner inner) : IProcessRunner
{
    private const string Sudo = "/usr/bin/sudo";
    private static readonly string[] Prefix =
        ["--", "/usr/bin/env", "-i", "PATH=/usr/sbin:/usr/bin:/sbin:/bin", "LC_ALL=C", "DEBIAN_FRONTEND=noninteractive"];

    private bool _hasRun;

    /// <summary>Gets whether <c>sudo</c> can still have credentials that a program of this runner made it cache.</summary>
    public bool MayHaveCredentials => _hasRun;

    /// <inheritdoc />
    public async Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        string[] arguments = [.. Prefix, startInfo.FileName, .. startInfo.ArgumentList];
        startInfo.FileName = Sudo;
        startInfo.ArgumentList.Clear();
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        _hasRun = true;
        return await inner.Run(startInfo, forward, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Makes <c>sudo</c> forget the credentials that it cached for this session, so no later program can elevate with them. It runs
    /// nothing when no program ran through this runner or <c>sudo</c> does not exist.
    /// </summary>
    /// <param name="observer">Runs the read-only programs.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    public async Task<Result> Forget(IProcessRunner observer, CancellationToken cancellationToken)
    {
        if (!_hasRun || await IsMissing(observer, cancellationToken).ConfigureAwait(false))
        {
            _hasRun = false;
            return Result.Ok();
        }

        var (_, failure) = await PackageReaderSupport.Run(inner, Sudo, "sudo", ["-k"], cancellationToken).ConfigureAwait(false);
        _hasRun = failure is not null;
        return failure is null ? Result.Ok() : Result.Error($"{failure} No program of the account was started, because it could elevate with them.");
    }

    /// <summary>Reports whether <c>sudo</c> certainly does not exist. Any other failure to read it counts as existing.</summary>
    private static async Task<bool> IsMissing(IProcessRunner observer, CancellationToken cancellationToken)
    {
        var (_, failure) = await PackageReaderSupport.Run(observer, "/usr/bin/stat", "stat", ["--format=%f", "--", Sudo], cancellationToken).ConfigureAwait(false);

        // WHY: The error of a stat that cannot start can end with the same words, and says nothing about sudo.
        return failure is not null
            && failure.StartsWith("stat failed", StringComparison.Ordinal)
            && failure.Contains("No such file or directory", StringComparison.Ordinal);
    }
}
