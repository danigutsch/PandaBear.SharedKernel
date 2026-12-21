using SharedKernel.Processes;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Age;

namespace SharedKernel.ServiceRecovery;

/// <summary>Orchestrates capture, final fencing, independent restoration and protected repository verification.</summary>
public sealed class RecoveryEngine
{
    private readonly IToolRunner _runner;
    private readonly string _docker;
    private readonly ProcessAgeTool _age;
    private readonly TimeProvider _time;

    /// <summary>Creates a native provider using the declared program resolver and bounded tool runner.</summary>
    /// <param name="runner">Runs the native Docker and age tools.</param>
    /// <param name="programs">Resolves absolute executable paths.</param>
    /// <exception cref="ArgumentNullException">The runner or resolver is null.</exception>
    /// <exception cref="RecoveryException">Docker is unavailable.</exception>
    public RecoveryEngine(IToolRunner runner, IExecutableResolver programs)
        : this(runner, programs, TimeProvider.System)
    {
    }

    /// <summary>Creates a native provider whose waits for a restored repository follow the supplied clock.</summary>
    /// <param name="runner">Runs the native Docker and age tools.</param>
    /// <param name="programs">Resolves absolute executable paths.</param>
    /// <param name="time">Bounds and paces the waits, such as <see cref="TimeProvider.System"/>.</param>
    /// <exception cref="ArgumentNullException">The runner, resolver or clock is null.</exception>
    /// <exception cref="RecoveryException">Docker is unavailable.</exception>
    public RecoveryEngine(IToolRunner runner, IExecutableResolver programs, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(programs);
        ArgumentNullException.ThrowIfNull(time);
        _runner = runner;
        _time = time;
        _docker = programs.Find("docker") ?? throw new RecoveryException("The Docker CLI is required.");
        _age = ProcessAgeTool.Find(runner, programs);
    }

    /// <summary>Captures the private repository, configuration and database together and encrypts the archive to the site's recipients.</summary>
    /// <param name="deployment">The source site deployment.</param>
    /// <param name="archive">New absolute encrypted archive path.</param>
    /// <param name="token">Read-only Forgejo token resolved from the site's separate API credential selector.</param>
    /// <param name="fence">Leave the source writer stopped and block the original database against this final archive.</param>
    /// <param name="ct">Cancellation token.</param>
    public async Task Backup(RecoveryDeployment deployment, string archive, string token, bool fence, CancellationToken ct)
    {
        var source = await Open(deployment, ct).ConfigureAwait(false);
        var lease = await RecoveryReservation.Acquire(source, ct).ConfigureAwait(false);
        await using var leaseLifetime = lease.ConfigureAwait(false);
        await RecoveryCapture.Capture(source, _age, archive, token, fence, ct).ConfigureAwait(false);
    }

    /// <summary>Checks the live source fence, restores the encrypted data into a fresh target and verifies the protected Git blob.</summary>
    /// <param name="source">The original fenced deployment.</param>
    /// <param name="target">Independent site and cluster with a stopped Forgejo and fresh storage.</param>
    /// <param name="archive">Final encrypted archive selected by the operator.</param>
    /// <param name="identity">Independent operator-selected archive decryption identity.</param>
    /// <param name="token">Read-only API token for the restored repository.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <exception cref="ArgumentNullException">The recovery identity is null.</exception>
    /// <exception cref="RecoveryException">The selected deployments are not independent or cannot be restored safely.</exception>
    public async Task Restore(RecoveryDeployment source, RecoveryDeployment target, string archive, AgeIdentityRef identity, string token, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var original = await Open(source, ct).ConfigureAwait(false);
        var destination = await Open(target, ct).ConfigureAwait(false);
        if (original.Cluster == destination.Cluster)
        {
            throw new RecoveryException("Restore requires two independent database clusters.");
        }

        var first = await RecoveryReservation.Acquire(original, ct).ConfigureAwait(false);
        await using var firstLifetime = first.ConfigureAwait(false);
        var second = await RecoveryReservation.Acquire(destination, ct).ConfigureAwait(false);
        await using var secondLifetime = second.ConfigureAwait(false);
        await RecoveryRestore.Restore(original, destination, _age, identity, archive, token, ct).ConfigureAwait(false);
    }

    /// <summary>Uses the supplied archive identity and a separate read-only API credential to verify the selected deployment independently.</summary>
    /// <param name="deployment">The restored deployment.</param>
    /// <param name="archive">The final encrypted archive.</param>
    /// <param name="identity">Archive decryption identity.</param>
    /// <param name="token">Read-only API token.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <exception cref="ArgumentNullException">The recovery identity is null.</exception>
    /// <exception cref="RecoveryException">The archive cannot be authenticated or the protected Git content differs.</exception>
    public async Task Verify(RecoveryDeployment deployment, string archive, AgeIdentityRef identity, string token, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(token);
        var target = await Open(deployment, ct).ConfigureAwait(false);
        using var stage = PlaintextWorkspace.Open("verify-" + target.Cluster, archive);
        {
            var bundle = Path.Join(stage.DirectoryPath, "bundle.tar");
            var decryption = await _age.DecryptFile(identity, archive, bundle, ct).ConfigureAwait(false);
            if (decryption.IsFailure)
            {
                throw new RecoveryException("The independent recovery identity could not decrypt the selected archive.");
            }

            var manifest = await RecoveryBundle.Unpack(bundle, stage.DirectoryPath, ct).ConfigureAwait(false);
            if ((int?)manifest["version"] != 1 || (string?)manifest["repository"] != deployment.Backup.Repository || (string?)manifest["path"] != deployment.Backup.Path
                || (string?)manifest["blob"] != await target.Docker.ReadBlob(target.Forgejo, deployment.Backup, token, ct).ConfigureAwait(false))
            {
                throw new RecoveryException("The deployment did not return the archived private Git blob.");
            }
        }
    }

    private async Task<RecoveryInstance> Open(RecoveryDeployment deployment, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(deployment);
        return await RecoveryInstance.Open(deployment, new RecoveryDocker(deployment, _runner, _docker), _time, ct).ConfigureAwait(false);
    }
}
