using System.Globalization;
using System.Security.Cryptography;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool;

/// <summary>Stages one native deployment and acknowledges only that attempt after its protected reads succeed.</summary>
internal sealed class ServiceTransaction(InventoryHost host, InventoryService[] services, ServiceGuest guest, ServiceInputs inputs)
{
    /// <summary>Unique compare-and-set token associated with the exact artifact and credential provenance.</summary>
    internal string Attempt { get; } = Guid.NewGuid().ToString("N") + ":" + inputs.Digest + ":" + inputs.Credentials;

    private string Roster => string.Join(' ', ServiceMember.Active(services).Select(member => member.Name));

    private string Helper => services.OfType<PostgresService>().FirstOrDefault() is { } db ? inputs.Images[db.Id]
        : services.OfType<PaperlessService>().FirstOrDefault() is { } archive ? inputs.Images[archive.Id + "-db"] : "-";

    /// <summary>Runs the reviewed Compose project under the normal locks and leaves the attempt pending.</summary>
    internal async Task<Result> Start(ServiceObservation state, ServicePasswords passwords, CancellationToken token)
    {
        var management = host.Management!;
        var assets = new ServiceAssets(inputs.Assets);
        var sameArtifact = state.Digest == inputs.Digest || state.Pending.EndsWith(":" + inputs.Digest + ":" + inputs.Credentials, StringComparison.Ordinal);
        var command = ServiceGuest.Script(GuestServiceFiles.Lock, [management.StateRoot, host.Id, management.Project, GuestServiceFiles.Apply,
            state.Digest, state.Credentials, inputs.Digest, inputs.Credentials, inputs.Compose.Length.ToString(CultureInfo.InvariantCulture),
            sameArtifact ? string.Join(' ', state.Recreate) : string.Empty, Roster, Helper, state.Pending, Attempt, .. ServiceGuest.Layout(services), "--assets", .. assets.Arguments]);
        var framed = passwords.Frame(inputs.Compose, assets.Contents);
        try
        {
            return await guest.Send(command, framed, token).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(framed);
        }
    }

    /// <summary>Rechecks reservations and stores acceptance only if no competing attempt superseded this one.</summary>
    internal async Task<Result> Accept(CancellationToken token)
    {
        var management = host.Management!;
        var command = ServiceGuest.Script(GuestServiceFiles.Lock, [management.StateRoot, host.Id, management.Project, GuestServiceFiles.Accept,
            Attempt, inputs.Digest, inputs.Credentials, Roster, Helper, .. ServiceGuest.Layout(services)]);
        return await guest.Send(command, [], token).ConfigureAwait(false);
    }
}
