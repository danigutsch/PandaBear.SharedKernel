namespace SharedKernel.ServiceRecovery;

/// <summary>Excludes simultaneous provisioning of the selected project and concurrent recovery through an alias of its cluster.</summary>
internal sealed class RecoveryReservation(RecoveryLease project, RecoveryLease cluster) : IAsyncDisposable
{
    /// <summary>Takes the same project reservation as service deployment and revalidates the native identity under it.</summary>
    /// <exception cref="RecoveryException">The selected resources changed while the deployment reservation was being acquired.</exception>
    internal static async Task<RecoveryReservation> Acquire(RecoveryInstance selected, CancellationToken ct)
    {
        var project = await RecoveryLease.Acquire(selected, "site-operation-" + selected.Deployment.Project, ct).ConfigureAwait(false);
        try
        {
            var observed = await RecoveryInstance.Open(selected.Deployment, selected.Docker, selected.Time, ct).ConfigureAwait(false);
            if (observed.Cluster != selected.Cluster || observed.Forgejo != selected.Forgejo || observed.Postgres != selected.Postgres)
            {
                throw new RecoveryException("The selected deployment changed while acquiring the project reservation.");
            }

            var cluster = await RecoveryLease.Acquire(selected, "service-recovery-" + selected.Cluster, ct).ConfigureAwait(false);
            return new(project, cluster);
        }
        catch
        {
            await project.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Releases both reservations, including the project when cluster teardown fails.</summary>
    public async ValueTask DisposeAsync()
    {
        try
        {
            await cluster.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            await project.DisposeAsync().ConfigureAwait(false);
        }
    }
}
