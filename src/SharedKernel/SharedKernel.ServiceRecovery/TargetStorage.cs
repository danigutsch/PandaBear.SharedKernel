namespace SharedKernel.ServiceRecovery;

/// <summary>Stages content beside the target mounts and retains the original directory inodes until verification.</summary>
internal sealed class TargetStorage(RecoveryInstance target, string helper, string stage)
{
    private bool _ownsStaging;

    /// <summary>Finds this transaction's helper on the daemon or creates a new one for its private staging directory.</summary>
    /// <exception cref="RecoveryException">Several helpers claim the same operation.</exception>
    internal static async Task<TargetStorage> Open(RecoveryInstance target, string run, CancellationToken ct)
    {
        var reservation = "io.sharedkernel.recovery.transaction=" + run;
        var existing = await target.Docker.Helpers(reservation, ct).ConfigureAwait(false);
        if (existing.Length > 1)
        {
            throw new RecoveryException("The recovery transaction has an ambiguous native helper.");
        }

        var helper = existing.Length == 1 ? existing[0] : await target.Docker.Run(ct, "create", "--network", "none", "--user", "0", "--label", reservation,
            "--mount", "type=bind,src=" + target.Deployment.Forgejo.StorageRoot + ",dst=/site", "--entrypoint", "sleep", target.Image, "86400").ConfigureAwait(false);
        var storage = new TargetStorage(target, helper, "/site/.service-recovery-" + run);
        await target.Docker.Run(ct, "start", helper).ConfigureAwait(false);
        var owner = await storage.Exec(ct, "sh", "-ec", "if test -f \"$1/owner\"; then cat \"$1/owner\"; else echo absent; fi", "recovery", storage.Staging).ConfigureAwait(false);
        storage._ownsStaging = RecoveryDocker.ParseBoolean(owner, run, "absent");
        return storage;
    }

    /// <summary>Checks empty target mounts and extracts into distinct sibling staging directories.</summary>
    /// <exception cref="RecoveryException">An existing target mount is occupied.</exception>
    internal async Task Prepare(string local, string run, CancellationToken ct)
    {
        foreach (var name in new[] { "data", "config" })
        {
            var path = "/site/" + name;
            await Exec(ct, "sh", "-ec", "test -d \"$1\" && test ! -L \"$1\"", "recovery", path).ConfigureAwait(false);
            if (!await IsEmpty(path, ct).ConfigureAwait(false))
            {
                throw new RecoveryException("The recovery target requires empty repository and configuration mounts.");
            }
        }

        await Exec(ct, "sh", "-ec", """
            test ! -e "$1" && test ! -L "$1"
            scratch=$(mktemp -d /site/.service-recovery-stage-XXXXXXXX)
            echo "$2" > "$scratch/owner"
            mv -T "$scratch" "$1"
            """, "recovery", Staging, run).ConfigureAwait(false);
        _ownsStaging = true;
        foreach (var name in new[] { "data", "config" })
        {
            var tar = name + ".tar";
            await target.Docker.Run(ct, "cp", Path.Join(local, tar), helper + ":/tmp/" + tar).ConfigureAwait(false);
            await Exec(ct, "mkdir", Staging + "/" + name).ConfigureAwait(false);
            await Exec(ct, "tar", "-xpf", "/tmp/" + tar, "-C", Staging + "/" + name).ConfigureAwait(false);
        }

    }

    private string Staging => stage;

    /// <summary>Moves the staged trees into place while retaining both original directories.</summary>
    /// <exception cref="RecoveryException">The selected source, target or native operation did not satisfy the recovery preconditions.</exception>
    internal async Task Install(CancellationToken ct)
    {
        foreach (var name in new[] { "data", "config" })
        {
            var destination = "/site/" + name;
            if (!await IsEmpty(destination, ct).ConfigureAwait(false))
            {
                throw new RecoveryException("A recovery target mount changed during staging.");
            }

            await Exec(ct, "mv", destination, Staging + "/original-" + name).ConfigureAwait(false);
            await Exec(ct, "mv", Staging + "/" + name, destination).ConfigureAwait(false);
        }
    }

    /// <summary>Restores the original target directories in reverse swap order.</summary>
    internal async Task Rollback(CancellationToken ct)
    {
        if (!_ownsStaging)
        {
            return;
        }

        foreach (var name in new[] { "config", "data" })
        {
            // Derive progress from atomic renames, including a native rename whose acknowledgement was interrupted.
            await Exec(ct, "sh", "-ec", """
                if test -d "$1/original-$2"; then
                    if test -d "/site/$2"; then
                        test ! -e "$1/$2"
                        mv "/site/$2" "$1/$2"
                    fi
                    mv "$1/original-$2" "/site/$2"
                fi
                """, "recovery", Staging, name).ConfigureAwait(false);
        }
    }

    /// <summary>Removes only staging owned by this attempted installation.</summary>
    internal async Task Cleanup()
    {
        try
        {
            if (_ownsStaging && RecoveryDocker.ParseBoolean(await target.Docker.Inspect(helper, "{{.State.Running}}", CancellationToken.None).ConfigureAwait(false), "true", "false"))
            {
                await Exec(CancellationToken.None, "rm", "-rf", Staging).ConfigureAwait(false);
            }
        }
        finally
        {
            await target.Docker.Run(CancellationToken.None, "rm", "--force", helper).ConfigureAwait(false);
        }
    }

    private async Task<bool> IsEmpty(string path, CancellationToken ct)
    {
        var observation = await Exec(ct, "sh", "-ec", """
            first=$(find "$1" -mindepth 1 -maxdepth 1 -print -quit)
            if test -z "$first"; then echo empty; else echo occupied; fi
            """, "recovery", path).ConfigureAwait(false);
        return RecoveryDocker.ParseBoolean(observation, "empty", "occupied");
    }

    private async Task<string> Exec(CancellationToken ct, params string[] arguments) => await target.Docker.Run(ct, ["exec", helper, .. arguments]).ConfigureAwait(false);
}
