using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>The authenticated core REST routes that a plain Home Assistant container serves: the configuration check and the restart service.</summary>
internal sealed class HomeAssistantCore(HttpClient http, Uri origin, string token)
{
    /// <summary>Asks the appliance to validate the configuration it holds on disk, as the native check does before it restarts.</summary>
    /// <exception cref="InvalidDataException">The appliance answered neither valid nor invalid.</exception>
    internal async Task<bool> CheckConfiguration(CancellationToken ct)
    {
        using var request = Request(HttpMethod.Post, "/api/config/core/check_config");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var body = JsonNode.Parse(await BoundedReader.ReadContent(response.Content, 1_048_576, ct).ConfigureAwait(false) ?? throw Invalid());
        return (string?)body?["result"] switch
        {
            "valid" => true,
            "invalid" => false,
            _ => throw Invalid()
        };
    }

    /// <summary>Calls the appliance's own restart service. It closes the connection on its way down, which is the restart working, so a lost connection is not an error.</summary>
    /// <exception cref="InvalidDataException">The appliance answered the call with a refusal.</exception>
    internal async Task Restart(CancellationToken ct)
    {
        using var request = Request(HttpMethod.Post, "/api/services/homeassistant/restart");
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidDataException("Home Assistant refused to restart.");
            }
        }
        catch (Exception ex) when (ex is HttpRequestException { StatusCode: null } or IOException)
        {
            // The settling is done by the caller, which waits for the appliance to stop and to answer again.
        }
    }

    private HttpRequestMessage Request(HttpMethod method, string path) => new(method, new Uri(origin, path))
    {
        Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) },
        Content = new StringContent("{}", Encoding.UTF8, "application/json")
    };

    private static InvalidDataException Invalid() => new("The native Home Assistant response was incomplete or refused.");
}
