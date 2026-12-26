using System.Text;
using SharedKernel.Convergence;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Makes the SSH client of the account know declared hosts with pinned host keys: one file with the pins, one with the host blocks, and the
/// <c>Include</c> of the latter as the first line of <c>.ssh/config</c>. Only the owner can read these files. A host that is no longer declared
/// loses its block and its pins, and everything else in <c>.ssh/config</c> stays.
/// </summary>
public sealed class SshClientStep : IConvergenceStep
{
    private readonly SshClientDeclaration _declaration;
    private readonly IReadOnlyList<SshHost> _hosts;
    private readonly string _home;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The file names.</param>
    /// <param name="hosts">The hosts.</param>
    /// <param name="home">The absolute home directory of the account. On Linux no part of its path may be a symbolic link.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An argument is invalid. The message quotes nothing of a host.</exception>
    public SshClientStep(SshClientDeclaration declaration, IReadOnlyList<SshHost> hosts, string home)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(hosts);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        DeclarationRules.ThrowIfInvalid(SshClientText.Problem(hosts), nameof(hosts));
        _declaration = declaration;
        _hosts = hosts;
        _home = HomeDescent.Normalize(home);
    }

    /// <inheritdoc />
    public string Name => "ssh-client";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        if (OperatingSystem.IsWindows())
        {
            throw new InvalidOperationException("The files of the SSH client need the permissions of Linux or macOS.");
        }

        // WHY: The configuration comes last, so an interrupted apply never includes a file that is missing or whose pins are missing.
        PlannedChange?[] changes =
        [
            await Plan(_declaration.KnownHosts, Fixed(_declaration.KnownHosts, SshClientText.KnownHosts(_hosts)), cancellationToken).ConfigureAwait(false),
            await Plan(_declaration.Fragment, Fixed(_declaration.Fragment, SshClientText.Fragment(_hosts, _declaration.KnownHosts)), cancellationToken).ConfigureAwait(false),
            await Plan("config", installed => SshClientText.Including(installed, _declaration.Fragment), cancellationToken).ConfigureAwait(false),
        ];
        return StepGuard.Planned([.. changes.OfType<PlannedChange>()]);
    }).ConfigureAwait(false);

    private static Func<ReadOnlyMemory<byte>?, ReadOnlyMemory<byte>> Fixed(string name, string text)
    {
        var header = Encoding.UTF8.GetBytes(SshClientText.Header);
        var content = Encoding.UTF8.GetBytes(text);

        // WHY: A declared name can be that of a private key or of another file of the user. An empty file holds nothing to lose.
        return installed => installed is not { IsEmpty: false } present || present.Span.StartsWith(header)
            ? content
            : throw new InvalidOperationException($".ssh/{name} was not written by this step, so it is not replaced. Move it away, or declare another name.");
    }

    private async Task<PlannedChange?> Plan(
        string name, Func<ReadOnlyMemory<byte>?, ReadOnlyMemory<byte>> render, CancellationToken cancellationToken)
    {
        HomeDescent descent = new(_home, RepositoryPath.Parse($".ssh/{name}"), AllowsGroupWrite: false);
        var installed = await HomeWrite.Observe(descent, cancellationToken).ConfigureAwait(false);
        return new HomeWrite(descent, installed, render(installed?.Content), HomeFileAccess.OwnerOnly).Plan();
    }
}
