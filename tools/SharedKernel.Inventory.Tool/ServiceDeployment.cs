using System.Globalization;
using System.Security.Cryptography;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Results;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Plans, explicitly applies and independently verifies one host's declared service placement.</summary>
internal sealed class ServiceDeployment(InventoryHost selectedHost, InventoryService[] services, ServiceGuest guest, ServiceInputs inputs)
{
    // A sentinel after cat preserves trailing newlines in the exact password across POSIX command substitution.
    private const string Authenticate = """
        PGPASSWORD=$(cat; printf x); PGPASSWORD=${PGPASSWORD%x}
        export PGPASSWORD PGCONNECT_TIMEOUT=8
        exec psql -X -w -h "$2" -U postgres -d "$1" -Atqc 'SELECT 1' >/dev/null 2>&1
        """;

    /// <summary>Executes one service command against approved inputs and pinned guest observations.</summary>
    internal static async Task<Result> Run(ManagedHost host, ServiceInputs inputs, string verb, string? identity, TextWriter report, CancellationToken token)
    {
        var services = host.Site.Services.Where(service => service.Host == host.Host.Id).OrderBy(static service => service.Id, StringComparer.Ordinal).ToArray();
        return await new ServiceDeployment(host.Host, services, ServiceGuest.Connect(host), inputs).Run(verb,
            (databases, ct) => ServicePasswords.Read(databases, inputs.SecretRoot, identity!, ct), report, token).ConfigureAwait(false);
    }

    /// <summary>Executes a selected placement with the native observation, credential and apply boundaries supplied by its caller.</summary>
    internal async Task<Result> Run(string verb,
        Func<PostgresService[], CancellationToken, Task<Result<ServicePasswords>>> openPasswords, TextWriter report, CancellationToken token)
    {
        var state = await ServiceObservation.Read(selectedHost, guest.Observer, inputs, services, token).ConfigureAwait(false);
        if (state.IsFailure)
        {
            return state.ToResult();
        }

        var databases = services.OfType<PostgresService>().ToArray();
        if (!state.Value.ExtraMembers && await GuestRecoveryInterlock.BlockedDatabase(databases, state.Value.Containers, guest.Observer, token).ConfigureAwait(false) is { } blocked)
        {
            await report.WriteLineAsync(("resolve recovery or database availability before reconciling " + blocked).AsMemory(), token).ConfigureAwait(false);
            return verb == "plan" ? Result.Ok() : Result.Error("The existing database is unavailable, fenced or has unfinished recovery. Service reconciliation requires a writable deployment.");
        }

        foreach (var difference in state.Value.Changes)
        {
            await report.WriteLineAsync(difference.AsMemory(), token).ConfigureAwait(false);
        }

        if (verb == "plan" || state.Value.Changes.Count == 0)
        {
            return Result.Ok();
        }

        if (verb == "verify")
        {
            return Result.Error("Service verification found differences on the selected guest.");
        }

        if (state.Value.ExtraMembers)
        {
            return Result.Error("An existing service requires a reviewed removal or storage migration before this placement can be applied.");
        }

        var opened = await openPasswords(databases, token).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.ToResult();
        }

        using var passwords = opened.Value;
        return await Apply(state.Value, passwords, databases, token).ConfigureAwait(false);
    }

    private async Task<Result> Apply(ServiceObservation state, ServicePasswords passwords, PostgresService[] databases, CancellationToken token)
    {
        if (state.Credentials != inputs.Credentials)
        {
            var authentication = await AuthenticateExisting(guest.Observer, guest, passwords, databases, state.Containers, token).ConfigureAwait(false);
            if (authentication.IsFailure)
            {
                return authentication;
            }
        }

        var management = selectedHost.Management!;
        var command = ServiceGuest.Script(GuestServiceFiles.Lock, [management.StateRoot, selectedHost.Id, management.Project, GuestServiceFiles.Apply,
            state.Digest, state.Credentials, inputs.Digest, inputs.Credentials, inputs.Compose.Length.ToString(CultureInfo.InvariantCulture),
            state.Digest == inputs.Digest ? string.Join(' ', state.Recreate) : string.Empty, string.Join(' ', services.Select(static service => service.Id)), inputs.Images[services[0].Id], .. ServiceGuest.Layout(services)]);
        var framed = passwords.Frame(inputs.Compose);
        try
        {
            var applied = await guest.Send(command, framed, token).ConfigureAwait(false);
            if (applied.IsFailure)
            {
                return applied;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(framed);
        }

        var after = await ServiceObservation.Read(selectedHost, guest.Observer, inputs, services, token).ConfigureAwait(false);
        return after.IsFailure ? after.ToResult() : after.Value.Changes.Count == 0 ? Result.Ok() : Result.Error("Independent Docker and application readback did not converge.");
    }

    private static async Task<Result> AuthenticateExisting(IProcessRunner observer, ServiceGuest guest, ServicePasswords passwords, PostgresService[] databases, IReadOnlyDictionary<string, string> members, CancellationToken token)
    {
        foreach (var db in databases)
        {
            if (!members.TryGetValue(db.Id, out var container))
            {
                var empty = await ServiceGuest.Read(observer, "/bin/sh", ["-eu", "-c", """if [ -e "$1" ]; then find "$1" -mindepth 1 -maxdepth 1 -printf x -quit; fi""", "check-data", db.StorageRoot], token).ConfigureAwait(false);
                if (empty.IsSuccess && empty.Value.Length == 0)
                {
                    continue;
                }

                return Result.Error("An initialized database must be available to authenticate changed credentials before any mutation.");
            }

            var password = passwords.ForDatabase(db);
            try
            {
                var probe = HostCommandLine.Command("/usr/bin/docker", "exec", "-i", container, "/bin/sh", "-eu", "-c", Authenticate, "credential-check", db.DatabaseName, db.Id);
                var control = System.Text.Encoding.ASCII.GetBytes(RandomNumberGenerator.GetHexString(64));
                var bypassed = await guest.Send(probe, control, token).ConfigureAwait(false);
                if (bypassed.IsSuccess)
                {
                    return Result.Error("The database accepted a negative authentication control. Its configured credential could not be verified.");
                }

                var result = await guest.Send(probe, password, token).ConfigureAwait(false);
                if (result.IsFailure)
                {
                    return Result.Error("The changed credential could not authenticate against the existing database. The deployment has not been changed.");
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(password);
            }
        }

        return Result.Ok();
    }
}
