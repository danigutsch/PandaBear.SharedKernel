using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool;

/// <summary>A Paperless archive: the web process with its private database and queue, and a document library on separate storage.</summary>
internal sealed class DeployedPaperless(PaperlessService archive) : DeployedService(archive.Id, archive.StorageRoot, archive.ExternalNetworks)
{
    /// <inheritdoc />
    internal override string StorageKind => "paperless";

    /// <inheritdoc />
    internal override IReadOnlyList<string> ExternalStorage => [Id + ".library", "paperless-library:" + archive.Library.MarkerSha256, archive.Library.Root, "-"];

    /// <inheritdoc />
    internal override IReadOnlyList<string> Processes => [Id, DatabaseProcess, Broker];

    /// <inheritdoc />
    internal override string DatabaseProcess => Id + "-db";

    /// <inheritdoc />
    internal override bool HasProtectedRead => true;

    private string Broker => Id + "-broker";

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The process does not belong to this archive.</exception>
    internal override void Describe(string process, ServiceLayout layout)
    {
        if (process == DatabaseProcess)
        {
            layout.Write("/var/lib/postgresql/data", StorageRoot + "/postgres");
        }
        else if (process == Broker)
        {
            layout.Write("/data", StorageRoot + "/redis");
        }
        else if (process == Id)
        {
            layout.Write("/usr/src/paperless/data", StorageRoot + "/data");
            foreach (var child in new[] { "media", "consume", "export" })
            {
                layout.Write("/usr/src/paperless/" + child, archive.Library.Root + "/" + child);
            }

            layout.Read("/run/paperless-library", archive.Library.Root + "/.paperless-library");
            layout.Publish("8000/tcp", archive.Http);
        }
        else
        {
            throw new ArgumentException("The selected document archive role has no native layout.", nameof(process));
        }
    }

    /// <inheritdoc />
    internal override async Task<string?> Unready(IProcessRunner observer, InventoryHost host, string process, string container, CancellationToken token)
        => process != Id || await GuestPaperlessReadback.Check(observer, host, archive, container, token).ConfigureAwait(false) ? null : "restore protected document original for " + Id;

    /// <inheritdoc />
    internal override async Task<Result> CheckInitialized(ServiceGuest guest, ServicePasswords passwords, IReadOnlyDictionary<string, string> containers, CancellationToken token)
        => await PaperlessCredentials.Check(archive, guest, passwords, containers, token).ConfigureAwait(false);

    /// <inheritdoc />
    internal override async Task<Result> VerifyCredentials(ServiceGuest guest, InventoryHost host, ServicePasswords passwords, IReadOnlyDictionary<string, string> containers, CancellationToken token)
        => await CheckInitialized(guest, passwords, containers, token).ConfigureAwait(false);
}
