using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// The programs of root in one run, and the credentials that <c>sudo</c> can have cached because of them, of a program that elevated without
/// this run, or from before the run.
/// </summary>
/// <param name="host">The host.</param>
/// <param name="apply">Whether the run changes the host. A plan runs <c>sudo -n</c>, which never asks for a password.</param>
internal sealed class SudoCredentials(WorkstationHost host, bool apply)
{
    private const string Sudo = "/usr/bin/sudo";

    private bool _mayHaveOthers;

    /// <summary>
    /// Gets the runner of the programs of root. One runner for every step lets <c>sudo</c> forget the credentials of all of them. The variable
    /// matters only to the program that installs packages.
    /// </summary>
    public SudoProcessRunner Runner { get; } = new(
        apply ? host.Changer : host.Observer, new Dictionary<string, string> { ["DEBIAN_FRONTEND"] = "noninteractive" })
    {
        NonInteractive = !apply,
    };

    /// <summary>
    /// Makes the next <see cref="Forget"/> of an apply run <c>sudo -k</c> although <see cref="Runner"/> did not elevate, because <c>sudo</c> can
    /// have credentials that this run cannot know of.
    /// </summary>
    public void ExpectOthers() => _mayHaveOthers |= apply && !host.IsWindows;

    /// <summary>Makes <c>sudo</c> forget its credentials, or returns why they can still be cached.</summary>
    /// <param name="cancellationToken">Cancels the work. A canceled token would leave the credentials in place.</param>
    public async Task<string?> Forget(CancellationToken cancellationToken)
    {
        var failure = Runner.MayHaveCredentials ? await Runner.Forget(host.Observer, cancellationToken).ConfigureAwait(false)
            : _mayHaveOthers ? await ForgetOthers(cancellationToken).ConfigureAwait(false)
            : null;
        _mayHaveOthers &= failure is not null;
        return failure is null ? null : $"{failure} The credentials of sudo can still be cached. Run sudo -k.";
    }

    /// <summary>Makes <c>sudo</c> forget its credentials before a program that the account can replace, such as podman on <c>PATH</c>, starts.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <exception cref="InvalidOperationException">The credentials can still be cached, so that program could elevate with them.</exception>
    public async Task Require(CancellationToken cancellationToken)
    {
        if (await Forget(cancellationToken).ConfigureAwait(false) is { } failure)
        {
            throw new InvalidOperationException(failure);
        }
    }

    private async Task<string?> ForgetOthers(CancellationToken cancellationToken)
    {
        try
        {
            if (await IsMissing(cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            _ = await HostProgram.Output(host.Changer, HostProgram.StartInfo(Sudo, "-k"), "sudo", cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
        {
            return exception.Message;
        }
    }

    /// <summary>Reports whether the host has no <c>sudo</c>, such as a container, which then has no credentials either.</summary>
    private async Task<bool> IsMissing(CancellationToken cancellationToken)
    {
        try
        {
            var output = await host.Observer.Run(HostProgram.StartInfo("/usr/bin/stat", "--format=%f", "--", Sudo), null, cancellationToken).ConfigureAwait(false);
            return output.ExitCode != 0 && output.StandardError.Contains("No such file or directory", StringComparison.Ordinal);
        }
        catch (InvalidOperationException)
        {
            // WHY: NixOS has neither program at this path. An apply without a step of root must still work there.
            return !File.Exists(Path.Join(host.SystemRoot, Sudo));
        }
    }
}
