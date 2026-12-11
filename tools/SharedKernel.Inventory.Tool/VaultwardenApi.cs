using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.Cryptography;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Sends the requests of the Bitwarden client protocol to a Vaultwarden server and reads bounded JSON answers. Bodies of refused requests are never read into messages.</summary>
internal sealed class VaultwardenApi
{
    private const int MaxBytes = 16_777_216;
    private readonly HttpClient http;
    private readonly string deviceId;
    private string? token;

    /// <summary>Creates a client that never follows a redirect that could forward a token or a password hash.</summary>
    /// <param name="http">The client, with no redirect handling of its own.</param>
    /// <param name="origin">The server origin.</param>
    /// <param name="deviceId">The device identity under which the server lists this client's sessions.</param>
    internal VaultwardenApi(HttpClient http, Uri origin, string deviceId)
    {
        this.http = http;
        this.deviceId = deviceId;
        http.BaseAddress = new Uri(origin.GetLeftPart(UriPartial.Authority) + "/");
    }

    /// <summary>Asks which key derivation the server announces for an account.</summary>
    /// <param name="email">The account address.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="HttpRequestException">The server did not answer successfully.</exception>
    /// <exception cref="InvalidDataException">The answer has no usable settings.</exception>
    internal async Task<BitwardenKdf> Prelogin(string email, CancellationToken ct)
    {
        var answer = await Send(HttpMethod.Post, "identity/accounts/prelogin", new JsonObject { ["email"] = email }, ct).ConfigureAwait(false) as JsonObject ?? throw Malformed();
        var iterations = Number(answer, "kdfIterations");
        return Number(answer, "kdf") switch
        {
            0 => new BitwardenKdf(false, iterations, 0, 0),
            1 => new BitwardenKdf(true, iterations, Number(answer, "kdfMemory"), Number(answer, "kdfParallelism")),
            _ => throw Malformed()
        };
    }

    /// <summary>Registers an account in the two steps of the current client flow. The first asks for an address verification token, which a server without outgoing mail hands back directly; the second sends only a derived hash and encrypted keys. Returns the status of the last step that ran.</summary>
    /// <param name="payload">The registration body, without the verification token.</param>
    /// <param name="ct">Cancels the requests.</param>
    /// <exception cref="HttpRequestException">The server answered with something other than acceptance or a refusal.</exception>
    internal async Task<HttpStatusCode> Register(JsonObject payload, CancellationToken ct)
    {
        var request = new JsonObject { ["email"] = payload["email"]!.GetValue<string>(), ["name"] = payload["name"]!.GetValue<string>(), ["receiveMarketingEmails"] = false };
        using var verification = await Dispatch(HttpMethod.Post, "identity/accounts/register/send-verification-email", request, ct).ConfigureAwait(false);
        if (verification.StatusCode != HttpStatusCode.OK)
        {
            return verification.StatusCode == HttpStatusCode.NoContent ? HttpStatusCode.Forbidden : verification.StatusCode;
        }

        var bytes = await BoundedReader.ReadContent(verification.Content, 8192, ct).ConfigureAwait(false);
        var tokenText = bytes is null ? string.Empty : Encoding.UTF8.GetString(bytes).Trim().Trim('"');
        if (tokenText.Length == 0)
        {
            return HttpStatusCode.Forbidden;
        }

        payload["emailVerificationToken"] = tokenText;
        using var response = await Dispatch(HttpMethod.Post, "identity/accounts/register/finish", payload, ct).ConfigureAwait(false);
        return response.StatusCode;
    }

    /// <summary>Signs in with the derived master password hash and returns the answer, or <see langword="null"/> when the server refuses the credential.</summary>
    /// <param name="email">The account address.</param>
    /// <param name="passwordHash">The master password hash in base64.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="HttpRequestException">The server answered with anything but success or a refusal of the credential.</exception>
    /// <exception cref="InvalidDataException">The server accepted the sign-in but returned no usable keys.</exception>
    internal async Task<JsonObject?> SignIn(string email, string passwordHash, CancellationToken ct)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["username"] = email.Trim(),
            ["password"] = passwordHash,
            ["scope"] = "api offline_access",
            ["client_id"] = "web",
            ["deviceType"] = "9",
            ["deviceIdentifier"] = deviceId,
            ["deviceName"] = "sharedkernel-inventory",
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, "identity/connect/token") { Content = new FormUrlEncodedContent(form) };
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            return null;
        }

        var answer = response.IsSuccessStatusCode ? await Read(response, ct).ConfigureAwait(false) as JsonObject : throw Failure(response.StatusCode);
        token = answer?["access_token"] is JsonValue { } value && value.TryGetValue<string>(out var text) && text.Length > 0 ? text : throw Malformed();
        return answer;
    }

    /// <summary>Sends an authenticated request and returns the JSON answer, or <see langword="null"/> for an empty body.</summary>
    /// <param name="method">The method.</param>
    /// <param name="path">The path below the origin, without a leading slash.</param>
    /// <param name="body">The JSON body, or <see langword="null"/>.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="HttpRequestException">The server did not answer or refused the request.</exception>
    /// <exception cref="InvalidDataException">The answer is larger than the limit or is not JSON.</exception>
    internal async Task<JsonNode?> Send(HttpMethod method, string path, JsonNode? body, CancellationToken ct)
    {
        using var response = await Dispatch(method, path, body, ct).ConfigureAwait(false);
        return response.IsSuccessStatusCode ? await Read(response, ct).ConfigureAwait(false) : throw Failure(response.StatusCode);
    }

    private async Task<HttpResponseMessage> Dispatch(HttpMethod method, string path, JsonNode? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
    }

    private static async Task<JsonNode?> Read(HttpResponseMessage response, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadContent(response.Content, MaxBytes, ct).ConfigureAwait(false) ?? throw Malformed();
        return bytes.Length == 0 ? null : JsonNode.Parse(bytes);
    }

    private static int Number(JsonObject node, string name)
        => node[name] is JsonValue value && value.TryGetValue<int>(out var number) ? number : throw Malformed();

    private static HttpRequestException Failure(HttpStatusCode status) => new($"The server answered {(int)status}.", null, status);

    private static InvalidDataException Malformed() => new("The server's answer was incomplete, oversized or not in the documented shape.");
}
