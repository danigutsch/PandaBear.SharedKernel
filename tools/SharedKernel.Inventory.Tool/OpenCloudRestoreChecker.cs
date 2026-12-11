using System.Net;
using System.Security.Cryptography;

namespace SharedKernel.Inventory.Tool;

/// <summary>Logs in to a restored instance and asks what it can actually serve; it only reads.</summary>
/// <remarks>
/// A restored instance can answer its status endpoint while it authenticates nobody, because the configuration and the identity store came from different
/// installs, and it can authenticate while no storage stands behind the login. Only a login, a drive listing and the content of known files tell these apart.
/// </remarks>
/// <param name="graph">The read-only client for the account being checked.</param>
internal sealed class OpenCloudRestoreChecker(OpenCloudGraph graph)
{
    /// <summary>Checks the login, the account's name, the drive count and every declared sentinel file.</summary>
    internal async Task<OpenCloudRestoreVerdict> Check(OpenCloudRestoreSite site, CancellationToken ct)
    {
        var me = await graph.Get("graph/v1.0/me?%24expand=appRoleAssignments", ct).ConfigureAwait(false);
        if (me.Status != HttpStatusCode.OK)
        {
            return Failed($"GET /graph/v1.0/me answered {(int)me.Status} as {site.Account}: the app token and the restored identity store do not describe the same install.");
        }

        var named = (string?)me.Body?["onPremisesSamAccountName"];
        if (named != site.Account)
        {
            return Failed($"Logged in as {site.Account} and was named '{named}'.");
        }

        if (me.Body?["appRoleAssignments"] is not System.Text.Json.Nodes.JsonArray roles)
        {
            return Failed($"GET /graph/v1.0/me did not report the role of {site.Account}, so the account cannot be shown to be ordinary.");
        }

        if (roles.Any(static role => (string?)role?["appRoleId"] == OpenCloudRoles.Administrator))
        {
            return new([], -1, 0, $"Refused: OpenCloud account '{site.Account}' holds the administrator role, but a restore check only reads what one ordinary account is served. Use the app token of an ordinary account. Nothing was read.");
        }

        var drives = await graph.Get("graph/v1.0/drives", ct).ConfigureAwait(false);
        if (drives.Status != HttpStatusCode.OK || drives.Body?["value"] is not System.Text.Json.Nodes.JsonArray list)
        {
            return Failed($"GET /graph/v1.0/drives answered {(int)drives.Status} to an account that just logged in.");
        }

        if (list.Count < site.MinimumDrives)
        {
            return new([$"The login worked and the instance listed {list.Count} drive(s), fewer than the {site.MinimumDrives} declared: the identity half of the backup came back and the storage half did not."], list.Count, 0);
        }

        var failures = new List<string>();
        foreach (var file in site.Files)
        {
            if (await Mismatch(file, ct).ConfigureAwait(false) is { } reason)
            {
                failures.Add(reason);
            }
        }

        return new(failures, list.Count, site.Files.Count - failures.Count);
    }

    private async Task<string?> Mismatch(OpenCloudSentinel file, CancellationToken ct)
    {
        var (status, bytes) = await graph.File(file.Path, ct).ConfigureAwait(false);
        if (status != HttpStatusCode.OK)
        {
            return $"Sentinel file '{file.Path}' answered {(int)status}: the files of the backup did not come back.";
        }

        return bytes is null ? $"Sentinel file '{file.Path}' is larger than {OpenCloudGraph.MaxFile} bytes."
            : Convert.ToHexStringLower(SHA256.HashData(bytes)) == file.Sha256 ? null : $"Sentinel file '{file.Path}' does not have the declared content: it changed or is another version.";
    }

    private static OpenCloudRestoreVerdict Failed(string reason) => new([reason], -1, 0);
}
