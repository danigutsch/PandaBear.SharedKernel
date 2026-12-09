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
            (selected, ct) => ServicePasswords.Read(selected, inputs.SecretRoot, identity!, ct), report, token).ConfigureAwait(false);
    }

    /// <summary>Executes a selected placement with the native observation, credential and apply boundaries supplied by its caller.</summary>
    internal async Task<Result> Run(string verb,
        Func<InventoryService[], CancellationToken, Task<Result<ServicePasswords>>> openPasswords, TextWriter report, CancellationToken token)
    {
        if (await ServiceNetworkObservation.Unavailable(services, guest.Observer, token).ConfigureAwait(false) is { } network)
        {
            await report.WriteLineAsync(("provide existing Docker bridge " + network).AsMemory(), token).ConfigureAwait(false);
            return verb == "plan" ? Result.Ok() : Result.Error("A declared external bridge is unavailable on the selected guest.");
        }

        var state = await ServiceObservation.Read(selectedHost, guest.Observer, inputs, services, token).ConfigureAwait(false);
        if (state.IsFailure)
        {
            return state.ToResult();
        }

        var databases = services.OfType<PostgresService>().ToArray();
        if (!state.Value.ExtraMembers && await GuestRecoveryInterlock.BlockedDatabase(databases, state.Value.Containers, guest.Observer, token, ServiceMember.Replicas(services)).ConfigureAwait(false) is { } blocked)
        {
            await report.WriteLineAsync(("resolve recovery or database availability before reconciling " + blocked).AsMemory(), token).ConfigureAwait(false);
            return verb == "plan" ? Result.Ok() : Result.Error("The existing database is unavailable, fenced or has unfinished recovery. Service reconciliation requires a writable deployment.");
        }

        foreach (var difference in state.Value.Changes)
        {
            await report.WriteLineAsync(difference.AsMemory(), token).ConfigureAwait(false);
        }

        if (verb != "apply")
        {
            return verb == "plan" || state.Value.Changes.Count == 0
                ? Result.Ok() : Result.Error("Service verification found differences on the selected guest.");
        }

        if (state.Value.Changes.Count == 0)
        {
            return await VerifyConverged(state.Value, openPasswords, token).ConfigureAwait(false);
        }

        if (state.Value.ExtraMembers)
        {
            return Result.Error("An existing service requires a reviewed removal or storage migration before this placement can be applied.");
        }

        var opened = await openPasswords(services, token).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.ToResult();
        }

        using var passwords = opened.Value;
        return await Apply(state.Value, passwords, databases, token).ConfigureAwait(false);
    }

    private async Task<Result> VerifyConverged(ServiceObservation state, Func<InventoryService[], CancellationToken, Task<Result<ServicePasswords>>> openPasswords, CancellationToken token)
    {
        var protectedServices = services.Where(service => service is VictoriaLogsService or AuthentikService { StandbySystemIdentifier: null }).ToArray();
        if (protectedServices.Length == 0)
        {
            return Result.Ok();
        }

        var opened = await openPasswords(protectedServices, token).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.ToResult();
        }

        using var passwords = opened.Value;
        return await VerifyCredentials(state, passwords, token).ConfigureAwait(false);
    }

    private async Task<Result> Apply(ServiceObservation state, ServicePasswords passwords, PostgresService[] databases, CancellationToken token)
    {
        if (state.Credentials != inputs.Credentials)
        {
            var replicas = ServiceMember.Replicas(services);
            var active = databases.Where(db => state.Containers.ContainsKey(db.Id) || !replicas.ContainsKey(db.Id)).ToArray();
            var authentication = await AuthenticateExisting(guest.Observer, guest, passwords, active, state.Containers, token).ConfigureAwait(false);
            if (authentication.IsFailure)
            {
                return authentication;
            }
        }

        var management = selectedHost.Management!;
        var assets = new ServiceAssets(inputs.Assets);
        var helper = databases.Length == 0 ? "-" : inputs.Images[databases[0].Id];
        var command = ServiceGuest.Script(GuestServiceFiles.Lock, [management.StateRoot, selectedHost.Id, management.Project, GuestServiceFiles.Apply,
            state.Digest, state.Credentials, inputs.Digest, inputs.Credentials, inputs.Compose.Length.ToString(CultureInfo.InvariantCulture),
            state.Digest == inputs.Digest ? string.Join(' ', state.Recreate) : string.Empty, string.Join(' ', ServiceMember.Active(services).Select(static member => member.Name)), helper, .. ServiceGuest.Layout(services), "--assets", .. assets.Arguments]);
        var framed = passwords.Frame(inputs.Compose, assets.Contents);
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

        foreach (var service in services.OfType<AuthentikService>().Where(identity => identity.StandbySystemIdentifier is null))
        {
            if (!await GuestIdentityReadback.Wait(guest.Observer, selectedHost, service, token).ConfigureAwait(false))
            {
                return Result.Error("The requested OIDC provider did not finish commissioning.");
            }
        }

        var after = await ServiceObservation.Read(selectedHost, guest.Observer, inputs, services, token).ConfigureAwait(false);
        if (after.IsFailure || after.Value.Changes.Count != 0)
        {
            return after.IsFailure ? after.ToResult() : Result.Error("Independent Docker and application readback did not converge.");
        }

        var standby = ServiceMember.Replicas(services);
        if (standby.Count > 0)
        {
            var replicas = databases.Where(db => standby.ContainsKey(db.Id)).ToArray();
            if (await GuestRecoveryInterlock.BlockedDatabase(replicas, after.Value.Containers, guest.Observer, token, standby).ConfigureAwait(false) is not null)
            {
                return Result.Error("A declared PostgreSQL replica failed its recovery-role or system identifier readback.");
            }

            var verified = await AuthenticateExisting(guest.Observer, guest, passwords, replicas, after.Value.Containers, token).ConfigureAwait(false);
            if (verified.IsFailure)
            {
                return verified;
            }
        }

        return await VerifyCredentials(after.Value, passwords, token).ConfigureAwait(false);
    }

    private async Task<Result> VerifyCredentials(ServiceObservation state, ServicePasswords passwords, CancellationToken token)
    {
        foreach (var logs in services.OfType<VictoriaLogsService>())
        {
            if (!await TelemetryReadback.Authenticate(guest, selectedHost, logs, state.Containers[logs.Id], passwords, token).ConfigureAwait(false))
            {
                return Result.Error("The approved VictoriaLogs credential did not pass protected readback.");
            }
        }

        foreach (var identity in services.OfType<AuthentikService>().Where(service => service.StandbySystemIdentifier is null))
        {
            var verified = await AuthentikReadback.Check(identity, passwords.OperatorToken(identity), token).ConfigureAwait(false);
            if (verified.IsFailure)
            {
                return verified;
            }
        }

        return Result.Ok();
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
