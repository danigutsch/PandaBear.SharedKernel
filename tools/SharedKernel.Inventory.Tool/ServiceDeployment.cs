using SharedKernel.InfrastructureInventory;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool;

/// <summary>Plans, explicitly applies and independently verifies one host's declared service placement.</summary>
internal sealed class ServiceDeployment(InventoryHost selectedHost, InventoryService[] services, ServiceGuest guest, ServiceInputs inputs, TimeProvider? time = null)
{
    private readonly DeployedService[] active = [.. DeployedService.Active(services)];
    private readonly Dictionary<string, string> replicas = DeployedService.Replicas(services);

    /// <summary>Executes one service command against approved inputs and pinned guest observations.</summary>
    public static async Task<Result> Run(ManagedHost host, ServiceInputs inputs, string verb, string? identity, TextWriter report, CancellationToken token)
    {
        var services = host.Site.Services.Where(service => service.Host == host.Host.Id).OrderBy(static service => service.Id, StringComparer.Ordinal).ToArray();
        return await new ServiceDeployment(host.Host, services, ServiceGuest.Connect(host), inputs).Run(verb,
            async (selected, ct) => await ServicePasswords.Read(selected, inputs.SecretRoot, identity!, ct).ConfigureAwait(false), report, token).ConfigureAwait(false);
    }

    /// <summary>Executes a selected placement with the native observation, credential and apply boundaries supplied by its caller.</summary>
    public async Task<Result> Run(string verb,
        Func<InventoryService[], CancellationToken, Task<Result<ServicePasswords>>> openPasswords, TextWriter report, CancellationToken token)
    {
        if (await ServiceNetworkObservation.Unavailable(services, guest.Observer, token).ConfigureAwait(false) is { } network)
        {
            await report.WriteLineAsync(("provide existing Docker bridge " + network).AsMemory(), token).ConfigureAwait(false);
            return verb == "plan" ? Result.Ok() : Result.Conflict("A declared external bridge is unavailable on the selected guest.");
        }

        var state = await ServiceObservation.Read(selectedHost, guest.Observer, inputs, services, token).ConfigureAwait(false);
        if (state.IsFailure)
        {
            return state.ToResult();
        }

        var databases = services.OfType<PostgresService>().ToArray();
        if (!state.Value.ExtraMembers && await GuestRecoveryInterlock.BlockedDatabase(databases, state.Value.Containers, guest.Observer, token, replicas).ConfigureAwait(false) is { } blocked)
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
                ? Result.Ok() : Result.Conflict("Service verification found differences on the selected guest.");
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
        return await Apply(state.Value, passwords, token).ConfigureAwait(false);
    }

    private async Task<Result> VerifyConverged(ServiceObservation state, Func<InventoryService[], CancellationToken, Task<Result<ServicePasswords>>> openPasswords, CancellationToken token)
    {
        var selected = active.Where(service => service.HasProtectedRead || replicas.ContainsKey(service.Id)).Select(service => service.Id).ToHashSet(StringComparer.Ordinal);
        var protectedServices = services.Where(service => selected.Contains(service.Id)).ToArray();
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

    private async Task<Result> Apply(ServiceObservation state, ServicePasswords passwords, CancellationToken token)
    {
        if (state.Credentials != inputs.Credentials)
        {
            foreach (var service in active.Where(service => state.Containers.ContainsKey(service.Id) || !replicas.ContainsKey(service.Id)))
            {
                var initialized = await service.CheckInitialized(guest, passwords, state.Containers, token).ConfigureAwait(false);
                if (initialized.IsFailure)
                {
                    return initialized;
                }
            }
        }

        var transaction = new ServiceTransaction(selectedHost, services, guest, inputs);
        var started = await transaction.Start(state, passwords, token).ConfigureAwait(false);
        if (started.IsFailure)
        {
            return started;
        }

        foreach (var service in active)
        {
            var commissioned = await service.Commission(guest.Observer, selectedHost, time ?? TimeProvider.System, token).ConfigureAwait(false);
            if (commissioned.IsFailure)
            {
                return commissioned;
            }
        }

        var after = await ServiceObservation.Read(selectedHost, guest.Observer, inputs, services, token, transaction.Attempt).ConfigureAwait(false);
        if (after.IsFailure || after.Value.Changes.Count != 0)
        {
            return after.IsFailure ? after.ToResult() : Result.Conflict("Independent Docker and application readback did not converge.");
        }

        var checkedCredentials = await VerifyCredentials(after.Value, passwords, token).ConfigureAwait(false);
        return checkedCredentials.IsFailure ? checkedCredentials : await transaction.Accept(token).ConfigureAwait(false);
    }

    private async Task<Result> VerifyCredentials(ServiceObservation state, ServicePasswords passwords, CancellationToken token)
    {
        if (replicas.Count > 0)
        {
            var databases = services.OfType<PostgresService>().Where(db => replicas.ContainsKey(db.Id)).ToArray();
            if (await GuestRecoveryInterlock.BlockedDatabase(databases, state.Containers, guest.Observer, token, replicas).ConfigureAwait(false) is not null)
            {
                return Result.Error("A declared PostgreSQL replica failed its recovery-role or system identifier readback.");
            }

            var verified = await GuestDatabaseCredentials.Check(guest, passwords, databases.Select(GuestDatabaseCredentials.From), state.Containers, token).ConfigureAwait(false);
            if (verified.IsFailure)
            {
                return verified;
            }
        }

        foreach (var service in active)
        {
            var verified = await service.VerifyCredentials(guest, selectedHost, passwords, state.Containers, token).ConfigureAwait(false);
            if (verified.IsFailure)
            {
                return verified;
            }
        }

        return Result.Ok();
    }
}
