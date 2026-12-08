namespace SharedKernel.ServiceRecovery;

/// <summary>Names and removes only the plaintext native resources owned by one journaled capture.</summary>
internal sealed class CaptureArtifacts(CaptureJournal journal)
{
    private string Label => "io.sharedkernel.recovery.capture=" + journal.Operation;

    private string Dump => "/tmp/service-backup-" + journal.Operation + ".dump";

    /// <summary>Copies the consistent database dump and both stopped-writer mount archives to the private controller workspace.</summary>
    internal async Task Collect(string folder, CancellationToken ct)
    {
        var source = journal.Source;
        await source.Docker.Run(ct, "exec", source.Postgres, "sh", "-ec", "umask 077; export PGPASSWORD=\"$POSTGRES_PASSWORD\"; exec pg_dump -w -U postgres -Fc -f \"$1\" --dbname=\"$2\"",
            "recovery", Dump, source.Database).ConfigureAwait(false);
        await source.Docker.Run(ct, "cp", source.Postgres + ":" + Dump, Path.Join(folder, RecoveryBundle.Database)).ConfigureAwait(false);
        var helper = await source.Docker.Run(ct, "create", "--network", "none", "--user", "0", "--label", Label, "--volumes-from", source.Forgejo + ":ro", "--entrypoint", "sh", source.Image,
            "-ec", "umask 077; tar -cpf /tmp/data.tar -C /var/lib/gitea . && tar -cpf /tmp/config.tar -C /etc/gitea .").ConfigureAwait(false);
        await source.Docker.Run(ct, "start", "--attach", helper).ConfigureAwait(false);
        foreach (var member in new[] { RecoveryBundle.Data, RecoveryBundle.Config })
        {
            await source.Docker.Run(ct, "cp", helper + ":/tmp/" + member, Path.Join(folder, member)).ConfigureAwait(false);
        }
    }

    /// <summary>Reclaims a partial dump and the labeled helper even after a controller was forcibly terminated.</summary>
    /// <exception cref="RecoveryException">The daemon returned an invalid capture helper identifier.</exception>
    internal async Task Remove(CancellationToken ct)
    {
        var source = journal.Source;
        var helpers = await source.Docker.Run(ct, "ps", "--all", "--quiet", "--no-trunc", "--filter", "label=" + Label).ConfigureAwait(false);
        foreach (var id in helpers.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (id.Length != 64 || !id.All(char.IsAsciiHexDigitLower))
            {
                throw new RecoveryException("The capture's plaintext helper identifier was invalid.");
            }

            await source.Docker.Run(ct, "rm", "--force", id).ConfigureAwait(false);
        }

        await source.Docker.Run(ct, "exec", source.Postgres, "rm", "-f", Dump).ConfigureAwait(false);
    }
}
