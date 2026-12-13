using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool;

/// <summary>An active Authentik instance: the web process and the worker that applies its blueprints.</summary>
internal sealed class DeployedAuthentik(AuthentikService identity) : DeployedService(identity.Id, identity.StorageRoot, identity.ExternalNetworks)
{
    /// <inheritdoc />
    internal override string StorageKind => "authentik";

    /// <inheritdoc />
    internal override IReadOnlyList<string> Processes => [Id, Id + "-worker"];

    /// <inheritdoc />
    internal override bool HasProtectedRead => true;

    /// <inheritdoc />
    internal override void Describe(string process, ServiceLayout layout)
    {
        layout.Write("/data", StorageRoot + "/data");
        layout.Write("/templates", StorageRoot + "/templates");
        layout.Read("/certs", StorageRoot + "/certs");
        layout.Read("/blueprints/local", layout.StateRoot + "/" + AuthentikBlueprintFiles.PublishedDirectory(identity) + "/blueprints");
        if (process == Id)
        {
            layout.Publish("9000/tcp", identity.Http);
        }
    }

    /// <inheritdoc />
    internal override async Task<string?> Unready(IProcessRunner observer, InventoryHost host, string process, string container, CancellationToken token)
        => process != Id || await GuestIdentityReadback.Check(observer, host, identity, token).ConfigureAwait(false) ? null : "restore OIDC discovery for " + Id;

    /// <inheritdoc />
    internal override async Task<Result> Commission(IProcessRunner observer, InventoryHost host, TimeProvider time, CancellationToken token)
        => await GuestIdentityReadback.Wait(observer, host, identity, time, token).ConfigureAwait(false)
            ? Result.Ok() : Result.Conflict("The requested OIDC provider did not finish commissioning.");

    /// <inheritdoc />
    internal override async Task<Result> VerifyCredentials(ServiceGuest guest, InventoryHost host, ServicePasswords passwords, IReadOnlyDictionary<string, string> containers, CancellationToken token)
        => await AuthentikReadback.Check(identity, passwords.OperatorToken(identity), token).ConfigureAwait(false);
}
