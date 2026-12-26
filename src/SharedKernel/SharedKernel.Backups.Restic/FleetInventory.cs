using System.Text.Json;
using SharedKernel.Secrets;

namespace SharedKernel.Backups.Restic;

/// <summary>The checked fleet inventory.</summary>
/// <param name="Server">The HTTPS address of the REST server.</param>
/// <param name="Machines">The machines, sorted by name.</param>
internal sealed record FleetInventory(Uri Server, IReadOnlyList<FleetMachine> Machines)
{
    private const int MaxBytes = 1024 * 1024;

    /// <summary>Reads the inventory after its recipients were checked, and decrypts exactly the checked bytes.</summary>
    /// <param name="root">The repository root.</param>
    /// <param name="declaration">The declaration.</param>
    /// <param name="host">The host.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">The inventory is refused. The message holds nothing of its content.</exception>
    public static async Task<FleetInventory> Read(string root, FleetDeclaration declaration, BackupHost host, CancellationToken cancellationToken)
    {
        var file = EncryptedFilePath.Create(declaration.Inventory).Value;
        var document = await VerifiedSopsDocument.Read(Path.GetFullPath(root), file, MaxBytes, cancellationToken).ConfigureAwait(false);
        if (document.IsFailure)
        {
            throw new InvalidOperationException(document.ErrorDetails!.Detail);
        }

        var identity = AgeIdentityRef.Create(BackupRules.ResolveHome(declaration.AgeIdentityFile, host.Home));
        if (identity.IsFailure)
        {
            throw new InvalidOperationException(identity.ErrorDetails!.Detail);
        }

        var decrypted = await document.Value.Decrypt(host.Sops(), identity.Value, cancellationToken).ConfigureAwait(false);
        if (decrypted.IsFailure)
        {
            throw new InvalidOperationException(decrypted.ErrorDetails!.Detail);
        }

        using var plaintext = decrypted.Value;
        return Parse(plaintext.AsSpan())
            ?? throw new InvalidOperationException($"{declaration.Inventory} is not a valid fleet inventory. The README describes its format.");
    }

    /// <summary>
    /// Reports whether local credentials belong to the account of a repository on the server of the inventory, so that they are never sent to
    /// another one.
    /// </summary>
    public bool Owns(RepositoryCredentials local, FleetRepository repository) =>
        local.Account == repository.Account
        && local.AccountPassword is not null
        && string.Equals(local.Repository.GetLeftPart(UriPartial.Authority), Server.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)
        && local.Repository.AbsolutePath.StartsWith($"{Server.AbsolutePath.TrimEnd('/')}/{repository.Account}/", StringComparison.Ordinal);

    private static FleetInventory? Parse(ReadOnlySpan<byte> json)
    {
        FleetInventoryDocument? document;
        try
        {
            document = JsonSerializer.Deserialize(json, BackupsJsonContext.Default.FleetInventoryDocument);
        }
        catch (JsonException)
        {
            return null;
        }

        if (document is not { Version: 1, Machines.Count: > 0 } || BackupRules.Endpoint(document.Server) is not { } server)
        {
            return null;
        }

        FleetMachine?[] machines = [.. document.Machines.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(pair => Machine(server, pair.Key, pair.Value))];
        var addresses = machines.Select(static machine => machine?.Repository?.Address).OfType<Uri>().ToArray();
        return machines.Contains(null) || addresses.Distinct().Count() != addresses.Length ? null : new FleetInventory(server, machines!);
    }

    private static FleetMachine? Machine(Uri server, string name, FleetMachineDocument? machine)
    {
        if (!BackupRules.IsSegment(name))
        {
            return null;
        }

        switch (machine)
        {
            case { DormantReason: { } reason, Repository: null, AccountPasswordItem: null, RepositoryPasswordItem: null }:
                return BackupRules.IsText(reason, 2048) ? new FleetMachine(name, null, reason) : null;
            case { DormantReason: null, Repository: { } path, AccountPasswordItem: { } account, RepositoryPasswordItem: { } repository }
                when BackupRules.IsText(account, 256) && BackupRules.IsText(repository, 256):
                var segments = path.Split('/');
                return segments.Length > 1 && segments.All(BackupRules.IsSegment)
                    ? new FleetMachine(name, new FleetRepository(new Uri($"{server.AbsoluteUri.TrimEnd('/')}/{path}"), segments[0], account, repository), null)
                    : null;
            default:
                return null;
        }
    }
}
