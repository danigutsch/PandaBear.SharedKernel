using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The backup routes of the core API: the upload route, and the two WebSocket commands that list and delete backups and have no REST form.</summary>
internal sealed class HomeAssistantBackups(HttpClient http, Uri origin, string token)
{
    private const string InfoCommand = "backup/info";
    private const string DeleteCommand = "backup/delete";
    private const string SupervisorCommand = "supervisor/api";

    /// <summary>The agent that core names for the appliance's own storage, the only location the Supervisor can delete from on its own.</summary>
    internal const string LocalAgent = "hassio.local";

    /// <summary>Hands the archive to the appliance, which parses and validates it and registers it at the agent without touching what is running.</summary>
    /// <exception cref="HttpRequestException">The appliance refused the archive; its status is kept.</exception>
    internal async Task Upload(string path, string agentId, CancellationToken ct)
    {
        var file = new FileStream(path, new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.Read, Options = FileOptions.Asynchronous | FileOptions.SequentialScan });
        await using (file.ConfigureAwait(false))
        {
            using var content = new MultipartFormDataContent();
            using var part = new StreamContent(file);
            part.Headers.ContentType = new MediaTypeHeaderValue("application/x-tar");
            content.Add(part, "file", Path.GetFileName(path));
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(origin, "/api/backup/upload?agent_id=" + Uri.EscapeDataString(agentId))) { Content = content };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
        }
    }

    /// <summary>Lists the agents that hold the backup, or null when it is not listed at all.</summary>
    /// <exception cref="InvalidDataException">The appliance refused the listing or answered something else.</exception>
    internal static async Task<IReadOnlyList<string>?> Locations(HomeAssistantSession session, string backupId, CancellationToken ct)
    {
        var listing = await session.Call(InfoCommand, [], ct).ConfigureAwait(false) as JsonObject ?? throw new InvalidDataException("The native Home Assistant response was incomplete or refused.");
        var backups = (listing["backups"] ?? new JsonArray()) as JsonArray ?? throw new InvalidDataException("The native Home Assistant response was incomplete or refused.");
        var held = backups.OfType<JsonObject>().FirstOrDefault(backup => (string?)backup["backup_id"] == backupId);
        return held is null ? null : [.. ((held["agents"] as JsonObject)?.Select(static agent => agent.Key) ?? []).Order(StringComparer.Ordinal)];
    }

    /// <summary>Deletes the backup from every agent that holds it; core's command takes no agent.</summary>
    /// <exception cref="InvalidDataException">The appliance refused the command.</exception>
    internal static async Task Delete(HomeAssistantSession session, string backupId, CancellationToken ct)
        => _ = await session.Call(DeleteCommand, new JsonObject { ["backup_id"] = backupId }, ct).ConfigureAwait(false);

    /// <summary>
    /// Deletes the backup from the appliance's own storage only, through the Supervisor API that core relays to an administrator.
    /// A <c>null</c> location is the Supervisor's name for local storage; every other location keeps its copy.
    /// </summary>
    /// <exception cref="InvalidDataException">The appliance refused the command.</exception>
    internal static async Task DeleteLocal(HomeAssistantSession session, string backupId, CancellationToken ct)
        => _ = await session.Call(SupervisorCommand, new JsonObject
        {
            ["endpoint"] = "/backups/" + Uri.EscapeDataString(backupId),
            ["method"] = "delete",
            ["data"] = new JsonObject { ["location"] = null },
            ["timeout"] = 120,
        }, ct).ConfigureAwait(false);
}
