using System.Runtime.Versioning;
using System.Text.Json;
using SharedKernel.Secrets;

namespace SharedKernel.Backups.Restic;

/// <summary>The checked fleet inventory.</summary>
/// <param name="Server">The HTTPS address of the REST server.</param>
/// <param name="Machines">The machines, sorted by name.</param>
[SupportedOSPlatform("linux")]
internal sealed record FleetInventory(Uri Server, IReadOnlyList<FleetMachine> Machines)
{
    private const int MaxBytes = 1024 * 1024;
    private const int MaxReasonLength = 2048;

    /// <summary>Reads the inventory and requires the declared server.</summary>
    /// <param name="root">The repository root.</param>
    /// <param name="declaration">The declaration.</param>
    /// <param name="host">The host.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">The inventory is refused. The message holds nothing of its content.</exception>
    public static async Task<FleetInventory> Read(string root, FleetDeclaration declaration, BackupHost host, CancellationToken cancellationToken)
    {
        var inventory = declaration.AgeIdentityFile is { } identityFile
            ? await ReadEncrypted(root, declaration.Inventory, identityFile, host, cancellationToken).ConfigureAwait(false)
            : await ReadPlain(root, declaration.Inventory, cancellationToken).ConfigureAwait(false);

        // WHY: The passwords go to the server of the inventory, so a changed one could send them to a server of its own. Encryption does not
        // prevent that, because the recipients are public.
        return BackupRules.IsSameEndpoint(inventory.Server, BackupRules.Endpoint(declaration.Server)!)
            ? inventory
            : throw new InvalidOperationException($"The server of {declaration.Inventory} is not the one that fleet.server of {BackupsConfiguration.RelativePath} declares.");
    }

    /// <summary>
    /// Reports whether local credentials belong to the account of a repository on the server of the inventory, so that they are never sent to
    /// another one.
    /// </summary>
    public bool Owns(RepositoryCredentials local, FleetRepository repository) =>
        local.Account == repository.Account
        && local.AccountPassword is not null
        && string.Equals(local.Repository.GetLeftPart(UriPartial.Authority), Server.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)
        && $"{local.Repository.AbsolutePath.TrimEnd('/')}/".StartsWith($"{Server.AbsolutePath.TrimEnd('/')}/{repository.Account}/", StringComparison.Ordinal);

    /// <summary>Reads the document after its recipients were checked, and decrypts exactly the checked bytes.</summary>
    private static async Task<FleetInventory> ReadEncrypted(string root, string path, string identityFile, BackupHost host, CancellationToken cancellationToken)
    {
        var document = await VerifiedSopsDocument.Read(Path.GetFullPath(root), EncryptedFilePath.Create(path).Value, MaxBytes, cancellationToken).ConfigureAwait(false);
        if (document.IsFailure)
        {
            var content = await RepositoryFile.Read(root, path, MaxBytes, cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException(content is not null && HasSopsMetadata(content) == false
                ? $"{path} is not encrypted with SOPS. Encrypt it, or name it *.json and remove fleet.ageIdentityFile."
                : document.ErrorDetails!.Detail);
        }

        var identity = AgeIdentityRef.Create(BackupRules.ResolveHome(identityFile, host.Home));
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
        return Parse(plaintext.AsSpan()) ?? throw Invalid(path);
    }

    private static async Task<FleetInventory> ReadPlain(string root, string path, CancellationToken cancellationToken)
    {
        var content = await RepositoryFile.Read(root, path, MaxBytes, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"{path} is not a readable file of at most 1 MiB that is reached without links.");
        return Parse(content) ?? throw (HasSopsMetadata(content) == true
            ? new InvalidOperationException($"{path} is encrypted with SOPS. Name it *.sops.json and declare fleet.ageIdentityFile, or store it as plain JSON.")
            : Invalid(path));
    }

    /// <summary>Returns the refusal of a content. It does not name the place of the problem, because a JSON path holds names of the inventory.</summary>
    private static InvalidOperationException Invalid(string path) =>
        new($"{path} is not a valid fleet inventory. The README describes its format.");

    /// <summary>Reports whether a JSON object has the member that SOPS adds, or returns <see langword="null"/> when the content is not a JSON object.</summary>
    private static bool? HasSopsMetadata(byte[] content)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.TryGetProperty("sops", out _) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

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
                return BackupRules.IsText(reason, MaxReasonLength) && (machine.BlockedBy is null || BackupRules.IsText(machine.BlockedBy, MaxReasonLength))
                    ? new FleetMachine(name, null, reason, machine.BlockedBy)
                    : null;
            case { DormantReason: null, BlockedBy: null, Repository: { } path, AccountPasswordItem: { } account, RepositoryPasswordItem: { } repository }
                when BackupRules.IsText(account, 256) && BackupRules.IsText(repository, 256):
                var segments = path.Split('/');
                return segments.All(BackupRules.IsSegment)
                    ? new FleetMachine(name, new FleetRepository(new Uri($"{server.AbsoluteUri.TrimEnd('/')}/{path}"), segments[0], account, repository))
                    : null;
            default:
                return null;
        }
    }
}
