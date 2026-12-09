using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads configuration entries and drives one REST config flow that this invocation started itself.</summary>
internal sealed class HomeAssistantEntries(HttpClient http, Uri origin, string token)
{
    private const string FlowPath = "/api/config/config_entries/flow";

    /// <summary>Lists the titles of the existing entries of one integration. Open flows are never listed, because only the WebSocket API can do that.</summary>
    /// <exception cref="InvalidDataException">The listing is not an array of entries.</exception>
    internal async Task<IReadOnlyList<string>> Titles(string domain, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(origin, "/api/config/config_entries/entry"));
        var rows = await Send(request, ct).ConfigureAwait(false) as JsonArray ?? throw Invalid();
        return [.. rows.OfType<JsonObject>().Where(row => (string?)row["domain"] == domain).Select(static row => (string?)row["title"]).OfType<string>()];
    }

    /// <summary>Starts a flow for the handler and returns its identifier.</summary>
    /// <exception cref="InvalidDataException">The appliance did not return a usable form.</exception>
    internal async Task<string> Start(string handler, CancellationToken ct)
    {
        var form = await Post(FlowPath, new JsonObject { ["handler"] = handler, ["show_advanced_options"] = false }, ct).ConfigureAwait(false) as JsonObject ?? throw Invalid();
        var id = (string?)form["flow_id"];
        return (string?)form["type"] == "form" && id is { Length: > 0 and <= 128 } && id.All(char.IsAsciiLetterOrDigit) ? id : throw Invalid();
    }

    /// <summary>Submits the values and reports whether the flow created an entry. A form answer means the appliance refused the values.</summary>
    /// <exception cref="InvalidDataException">The appliance returned an unusable answer.</exception>
    internal async Task<bool> Finish(string flow, JsonObject values, CancellationToken ct)
    {
        var done = await Post(FlowPath + "/" + flow, values, ct).ConfigureAwait(false) as JsonObject ?? throw Invalid();
        return (string?)done["type"] == "create_entry";
    }

    /// <summary>Aborts the flow that this invocation started and never any other.</summary>
    internal async Task Abort(string flow, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, new Uri(origin, FlowPath + "/" + flow));
        _ = await Send(request, ct).ConfigureAwait(false);
    }

    private async Task<JsonNode?> Post(string path, JsonObject data, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(origin, path)) { Content = new StringContent(data.ToJsonString(), Encoding.UTF8, "application/json") };
        return await Send(request, ct).ConfigureAwait(false);
    }

    private async Task<JsonNode?> Send(HttpRequestMessage request, CancellationToken ct)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return JsonNode.Parse(await BoundedReader.ReadContent(response.Content, 1_048_576, ct).ConfigureAwait(false) ?? throw Invalid());
    }

    private static InvalidDataException Invalid() => new("The native Home Assistant response was incomplete or refused.");
}
