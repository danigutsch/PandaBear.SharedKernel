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
    private static readonly string[] OtherDirectories = ["/run/wrappers/bin", "/usr/local/bin", "/opt/local/bin"];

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

    /// <summary>
    /// Gets a <c>sudo</c> of the host that this run cannot make forget its credentials, because it is not at the fixed path, or
    /// <see langword="null"/> when there is none or the run had nothing to forget.
    /// </summary>
    public string? Elsewhere { get; private set; }

    /// <summary>Makes <c>sudo</c> forget its credentials, or returns why they can still be cached. A <c>sudo</c> that cannot elevate has none.</summary>
    /// <param name="cancellationToken">Cancels the work. A canceled token would leave the credentials in place.</param>
    public async Task<string?> Forget(CancellationToken cancellationToken)
    {
        if (!Runner.MayHaveCredentials && !_mayHaveOthers)
        {
            return null;
        }

        var presence = await SudoReset.Find(host.Observer, host.SystemRoot, cancellationToken).ConfigureAwait(false);
        if (presence == SudoPresence.Missing)
        {
            Elsewhere = OtherDirectories.Select(static directory => directory + "/sudo").FirstOrDefault(path => File.Exists(Path.Join(host.SystemRoot, path)));
        }

        var failure = presence != SudoPresence.CanElevate ? null
            : Runner.MayHaveCredentials ? await Runner.Forget(host.Observer, cancellationToken).ConfigureAwait(false)
            : await SudoReset.Forget(host.Changer, cancellationToken).ConfigureAwait(false);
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
}
