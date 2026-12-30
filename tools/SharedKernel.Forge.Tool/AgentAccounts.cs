using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SharedKernel.Forgejo;
using SharedKernel.Repositories;

namespace SharedKernel.Forge.Tool;

/// <summary>Creates and limits accounts of coding agents through the administration API of a Forgejo instance.</summary>
internal sealed class AgentAccounts : IDisposable
{
    /// <summary>The value of <c>--type</c> for these accounts.</summary>
    public const string Type = "agent";

    /// <summary>
    /// The scopes that a token can get. <c>all</c> and the scopes for administration are left out, because an agent never
    /// needs them.
    /// </summary>
    public static readonly string[] TokenScopes =
    [
        .. new[] { "activitypub", "issue", "misc", "notification", "organization", "package", "repository", "user" }
            .SelectMany(static category => new[] { "read:" + category, "write:" + category }),
    ];

    private const string Operation = "Forgejo account";
    private const int MaxResponseBytes = 1024 * 1024;
    private const int PasswordLength = 40;
    private const string PasswordCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    // An instance can require a character of each kind, so the password always ends with one of each.
    private const string PasswordEnd = "aA1!";

    private readonly HttpClient _client;
    private readonly ForgeHttp _http;

    /// <summary>Creates the client, which sends every request as <paramref name="administrator"/>.</summary>
    public AgentAccounts(ForgeToolServices services, Uri forgejo, string administrator, string password)
    {
        _http = new ForgeHttp(Operation, MaxResponseBytes, services.Time, refused: static (message, status) => new ForgeException(message, (int)status));
        _client = ForgejoApiClient.Create(services.CreateHandler(), forgejo, ForgeToolServices.UserAgent, token: null);
        _client.Timeout = Timeout.InfiniteTimeSpan;
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{administrator}:{password}")));
    }

    /// <summary>Returns whether the account exists.</summary>
    /// <exception cref="InvalidDataException">An account with the name exists that is not an agent, or an agent with another email than <paramref name="email"/> when that is given.</exception>
    public async Task<bool> Exists(string name, string? email, CancellationToken cancellationToken)
    {
        var answer = await Send(HttpMethod.Get, "users/" + name, HttpStatusCode.OK, null, cancellationToken, HttpStatusCode.NotFound).ConfigureAwait(false);
        if (answer.Status == HttpStatusCode.NotFound)
        {
            return false;
        }

        // WHY: the limits take rights away and a token gives the rights of its account, so neither must ever reach the account
        // of a person who has the name.
        return OtherKind(answer, name, email) is { } kind
            ? throw new InvalidDataException($"{name} exists and is {kind}. Nothing was changed.")
            : true;
    }

    /// <summary>Creates the restricted account with a random password that is not kept.</summary>
    public async Task Create(string name, string email, CancellationToken cancellationToken) =>
        await Send(
            HttpMethod.Post,
            "admin/users",
            HttpStatusCode.Created,
            Json(writer =>
            {
                writer.WriteString("username", name);
                writer.WriteString("email", email);
                writer.WriteString("full_name", FullName(name));
                writer.WriteString("password", RandomNumberGenerator.GetString(PasswordCharacters, PasswordLength) + PasswordEnd);
                writer.WriteBoolean("must_change_password", false);
                writer.WriteBoolean("restricted", true);
                writer.WriteBoolean("send_notify", false);
            }),
            cancellationToken).ConfigureAwait(false);

    /// <summary>Takes away what an agent does not need. Forgejo accepts these limits only for an account that exists.</summary>
    public async Task Limit(string name, CancellationToken cancellationToken) =>
        await Send(
            HttpMethod.Patch,
            "admin/users/" + name,
            HttpStatusCode.OK,
            Json(static writer =>
            {
                writer.WriteBoolean("admin", false);
                writer.WriteBoolean("restricted", true);
                writer.WriteNumber("max_repo_creation", 0);
                writer.WriteBoolean("allow_create_organization", false);
                writer.WriteBoolean("allow_git_hook", false);
                writer.WriteBoolean("allow_import_local", false);
            }),
            cancellationToken).ConfigureAwait(false);

    /// <summary>Creates an access token, whose value the forge returns only once.</summary>
    /// <exception cref="ForgeException">The forge refuses the request or its answer holds no token.</exception>
    public async Task<AgentToken> CreateToken(string name, string title, IReadOnlyList<string> scopes, CancellationToken cancellationToken)
    {
        var answer = await Send(
            HttpMethod.Post,
            TokensOf(name),
            HttpStatusCode.Created,
            Json(writer =>
            {
                writer.WriteString("name", title);
                writer.WriteStartArray("scopes");
                foreach (var scope in scopes)
                {
                    writer.WriteStringValue(scope);
                }

                writer.WriteEndArray();
            }),
            cancellationToken).ConfigureAwait(false);
        try
        {
            using var document = JsonDocument.Parse(answer.Content);
            var value = document.RootElement.GetProperty("sha1").GetString();
            if (!string.IsNullOrEmpty(value) && value.All(char.IsAsciiLetterOrDigit))
            {
                return new AgentToken(document.RootElement.GetProperty("id").GetInt64(), value);
            }
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            // WHY: the exception can quote the answer, which holds the token, so it is dropped.
        }

        throw new ForgeException($"{Operation} returned an invalid response. Delete the token {title} of {name} at the forge.");
    }

    /// <summary>Deletes an access token.</summary>
    public async Task DeleteToken(string name, AgentToken token, CancellationToken cancellationToken) =>
        await Send(HttpMethod.Delete, string.Create(CultureInfo.InvariantCulture, $"{TokensOf(name)}/{token.Id}"), HttpStatusCode.NoContent, null, cancellationToken).ConfigureAwait(false);

    /// <summary>Disposes the client and its handler.</summary>
    public void Dispose() => _client.Dispose();

    private static string TokensOf(string name) => $"admin/users/{name}/tokens";

    // Forgejo has no type of account for agents. The full name is the mark, because it can be set in the request that creates
    // the account, so an account whose limits failed is still known, and because people see it.
    private static string FullName(string name) => $"{name} ({Type})";

    // Returns what the account is when it is not the agent that was asked for.
    private static string? OtherKind(ForgeAnswer answer, string name, string? email)
    {
        try
        {
            using var document = JsonDocument.Parse(answer.Content);
            var account = document.RootElement;
            if (account.GetProperty("is_admin").GetBoolean())
            {
                return "an administrator";
            }

            if (!account.GetProperty("restricted").GetBoolean() || !string.Equals(account.GetProperty("full_name").GetString(), FullName(name), StringComparison.OrdinalIgnoreCase))
            {
                return "a user, not an agent that this command created";
            }

            return email is null || string.Equals(account.GetProperty("email").GetString(), email, StringComparison.OrdinalIgnoreCase) ? null : "an agent with another email";
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // WHY: the exception can quote the answer, so it is dropped.
            throw new ForgeException($"{Operation} returned an invalid response.");
        }
    }

    private static byte[] Json(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    private async Task<ForgeAnswer> Send(HttpMethod method, string path, HttpStatusCode expected, byte[]? body, CancellationToken cancellationToken, HttpStatusCode? handled = null)
    {
        var request = new ForgeRequest(method, new Uri(_client.BaseAddress!, path), expected) { Body = body, Handled = handled, FailureDetail = $": {method} {path}." };
        try
        {
            return await _http.Send(_client, request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
        {
            throw new ForgeException(exception.Message, exception);
        }
    }
}
