using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool;

/// <summary>A VictoriaLogs store whose queries need a credential.</summary>
internal sealed class DeployedVictoriaLogs(VictoriaLogsService logs) : DeployedService(logs.Id, logs.StorageRoot, logs.ExternalNetworks)
{
    /// <inheritdoc />
    internal override string StorageKind => "victoria-logs";

    /// <inheritdoc />
    internal override string Health => string.Empty;

    /// <inheritdoc />
    internal override bool HasProtectedRead => true;

    /// <inheritdoc />
    internal override void Describe(string process, ServiceLayout layout)
    {
        layout.Write("/victoria-logs-data", StorageRoot);
        layout.Publish("9428/tcp", logs.Http);
    }

    /// <inheritdoc />
    internal override async Task<string?> Unready(IProcessRunner observer, InventoryHost host, string process, string container, CancellationToken token)
        => await TelemetryReadback.Check(observer, host, logs, container, token).ConfigureAwait(false) ? null : "restore telemetry API readiness for " + process;

    /// <inheritdoc />
    internal override async Task<Result> VerifyCredentials(ServiceGuest guest, InventoryHost host, ServicePasswords passwords, IReadOnlyDictionary<string, string> containers, CancellationToken token)
        => await TelemetryReadback.Authenticate(guest, host, logs, containers[Id], passwords, token).ConfigureAwait(false)
            ? Result.Ok() : Result.Error("The approved VictoriaLogs credential did not pass protected readback.");
}
