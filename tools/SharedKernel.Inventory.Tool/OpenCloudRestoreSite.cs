using static SharedKernel.Inventory.Tool.OpenCloudSiteFile;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>A private, versioned declaration of one restored OpenCloud instance and what it must serve.</summary>
/// <param name="Server">The scratch instance's origin; HTTPS, or plain HTTP only for a loopback address.</param>
/// <param name="Account">The account that must authenticate and be named back.</param>
/// <param name="AppTokenFile">A private local file holding an app token for the ordinary account; the restore check never uses the restored administrator password.</param>
/// <param name="MinimumDrives">The fewest drives the account may be served.</param>
/// <param name="Files">The files that must be served with exactly the declared content.</param>
internal sealed record OpenCloudRestoreSite(Uri Server, string Account, string AppTokenFile, int MinimumDrives, IReadOnlyList<OpenCloudSentinel> Files)
{
    /// <summary>Reads and validates the whole declaration before any file is opened or any request is made.</summary>
    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous or contains an unknown or unsafe value.</exception>
    internal static async Task<OpenCloudRestoreSite> Read(string path, CancellationToken ct)
    {
        var root = await OpenCloudSiteFile.Read(path, ["server", "account", "appTokenFile"], ["minimumDrives", "files"], ct).ConfigureAwait(false);
        var drives = root.TryGetValue("minimumDrives", out var count) ? Count(count, 1000) : 1;
        return drives >= 1
            ? new(OpenCloudNames.Origin(Text(root["server"])) ?? throw Invalid(), Scalar(root["account"], OpenCloudNames.IsUser),
                Scalar(root["appTokenFile"], static text => text.Length <= 4096), drives, root.TryGetValue("files", out var files) ? OpenCloudSentinel.ReadAll(files) : [])
            : throw Invalid();
    }
}
