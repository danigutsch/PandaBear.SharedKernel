
namespace SharedKernel.ServiceRecovery;

/// <summary>Holds the verified native identities of one selected deployment.</summary>
internal sealed class RecoveryInstance(RecoveryDeployment deployment, RecoveryDocker docker, string forgejo, string postgres, string image, string cluster, TimeProvider time)
{
    /// <summary>Gets the selected site and Compose project.</summary>
    internal RecoveryDeployment Deployment { get; } = deployment;
    /// <summary>Gets the scoped native Docker runner.</summary>
    internal RecoveryDocker Docker { get; } = docker;
    /// <summary>Gets the verified repository container ID.</summary>
    internal string Forgejo { get; } = forgejo;
    /// <summary>Gets the verified database container ID.</summary>
    internal string Postgres { get; } = postgres;
    /// <summary>Gets the immutable image ID of the selected Forgejo container.</summary>
    internal string Image { get; } = image;
    /// <summary>Gets the live PostgreSQL system identifier.</summary>
    internal string Cluster { get; } = cluster;
    /// <summary>Gets the clock that bounds the waits on this deployment.</summary>
    internal TimeProvider Time { get; } = time;
    /// <summary>Gets the validated PostgreSQL database name.</summary>
    internal string Database => Deployment.Postgres.DatabaseName;

    /// <summary>Resolves the existing containers and the native database cluster identifier.</summary>
    /// <exception cref="RecoveryException">The selected source, target or native operation did not satisfy the recovery preconditions.</exception>
    internal static async Task<RecoveryInstance> Open(RecoveryDeployment deployment, RecoveryDocker docker, TimeProvider time, CancellationToken ct)
    {
        var forgejo = await docker.Container(deployment.Forgejo.Id, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/var/lib/gitea"] = deployment.Forgejo.StorageRoot + "/data",
            ["/etc/gitea"] = deployment.Forgejo.StorageRoot + "/config"
        }, ct).ConfigureAwait(false);
        var postgres = await docker.Container(deployment.Postgres.Id, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/var/lib/postgresql"] = deployment.Postgres.StorageRoot
        }, ct).ConfigureAwait(false);
        var image = await docker.CheckImage(forgejo, deployment.Forgejo.Id, "codeberg.org/forgejo/forgejo", ct).ConfigureAwait(false);
        await docker.CheckImage(postgres, deployment.Postgres.Id, "docker.io/library/postgres", ct).ConfigureAwait(false);
        var cluster = await docker.Sql(postgres, "postgres", "SELECT system_identifier FROM pg_control_system()", ct).ConfigureAwait(false);
        if (cluster.Length is 0 or > 32 || !cluster.All(char.IsAsciiDigit))
        {
            throw new RecoveryException("Cannot establish the independent PostgreSQL cluster identity.");
        }

        return new RecoveryInstance(deployment, docker, forgejo, postgres, image, cluster, time);
    }

    /// <summary>Reads the source database connection flag independently.</summary>
    internal async Task<string> Protection(CancellationToken ct) => await Docker.Sql(Postgres, "postgres", $"SELECT datallowconn FROM pg_database WHERE datname='{Database}'", ct).ConfigureAwait(false);

    /// <summary>Reads the current Forgejo container running state.</summary>
    internal async Task<bool> IsRunning(CancellationToken ct) => RecoveryDocker.ParseBoolean(await Docker.Inspect(Forgejo, "{{.State.Running}}", ct).ConfigureAwait(false), "true", "false");

    /// <summary>Updates the source database connection flag and drains existing sessions when fencing.</summary>
    internal async Task SetConnections(bool allow, CancellationToken ct)
    {
        await Docker.Sql(Postgres, "postgres", $"ALTER DATABASE {Database} ALLOW_CONNECTIONS {(allow ? "true" : "false")}", ct).ConfigureAwait(false);
        if (!allow)
        {
            await Docker.Sql(Postgres, "postgres", $"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname='{Database}'", ct).ConfigureAwait(false);
        }
    }

    /// <summary>Waits for the restored protected Git file to become readable.</summary>
    internal async Task<string> WaitForBlob(string token, CancellationToken ct)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2), Time);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        while (true)
        {
            try
            {
                return await Docker.ReadBlob(Forgejo, Deployment.Backup, token, limit.Token).ConfigureAwait(false);
            }
            catch (RecoveryException) when (!limit.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), Time, limit.Token).ConfigureAwait(false);
            }
        }
    }
}
