using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using SharedKernel.Forgejo;
using SharedKernel.Repositories;

namespace SharedKernel.Forge.Forgejo;

/// <summary>Creates and limits accounts of coding agents through the administration API of a Forgejo instance.</summary>
public sealed class AgentAccounts : IDisposable
{
    /// <summary>The value of <c>--type</c> for these accounts.</summary>
    public const string Type = "agent";

    /// <summary>
    /// The scopes that a token can get. <c>all</c> and the scopes for administration are left out, because an agent never
    /// needs them.
    /// </summary>
    public static IReadOnlyList<string> TokenScopes { get; } =
    [
        .. new[] { "activitypub", "issue", "misc", "notification", "organization", "package", "repository", "user" }
            .SelectMany(static category => new[] { "read:" + category, "write:" + category }),
    ];

    /// <summary>What every message about a failed request starts with.</summary>
    internal const string Operation = "Forgejo account";
    private const int MaxResponseBytes = 1024 * 1024;

    private readonly HttpClient _client;
    private readonly ForgeHttp _http;

    /// <summary>Creates the client, which sends every request as <paramref name="administrator"/>.</summary>
    /// <param name="handler">The handler, which this object disposes. It must follow no redirect, so the password never reaches another address.</param>
    /// <param name="forgejo">The address of the Forgejo instance.</param>
    /// <param name="userAgent">The user agent of every request.</param>
    /// <param name="administrator">The name of an administrator of the instance.</param>
    /// <param name="password">The password of the administrator.</param>
    /// <param name="timeProvider">Measures the time limit of a request.</param>
    public AgentAccounts(HttpMessageHandler handler, Uri forgejo, ProductInfoHeaderValue userAgent, string administrator, string password, TimeProvider timeProvider)
    {
        _http = new ForgeHttp(Operation, MaxResponseBytes, timeProvider, refused: static (message, status) => new ForgeException(message, (int)status));
        _client = ForgejoApiClient.Create(handler, forgejo, userAgent, token: null);
        _client.Timeout = Timeout.InfiniteTimeSpan;
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{administrator}:{password}")));
    }

    /// <summary>Returns whether the account exists.</summary>
    /// <param name="name">The name of the account.</param>
    /// <param name="email">The address that the account must have, or <see langword="null"/> for any.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns><see langword="true"/> when the account exists and is an agent.</returns>
    /// <exception cref="ForgeException">The forge refuses or does not answer the request.</exception>
    /// <exception cref="InvalidDataException">An account with the name exists that is not an agent, or an agent with another email than <paramref name="email"/> when that is given.</exception>
    public async Task<bool> Exists(string name, string? email, CancellationToken ct)
    {
        var answer = await Send(HttpMethod.Get, "users/" + name, HttpStatusCode.OK, null, ct, HttpStatusCode.NotFound).ConfigureAwait(false);
        if (answer.Status == HttpStatusCode.NotFound)
        {
            return false;
        }

        // WHY: the limits take rights away and a token gives the rights of its account, so neither must ever reach the account
        // of a person who has the name.
        return AgentAccountJson.OtherKind(answer.Content, name, email) is { } kind
            ? throw new InvalidDataException($"{name} exists and is {kind}. Nothing was changed.")
            : true;
    }

    /// <summary>Creates the restricted account with a random password that is not kept.</summary>
    /// <param name="name">The name of the account.</param>
    /// <param name="email">The address of the account.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="ForgeException">The forge refuses or does not answer the request.</exception>
    public async Task Create(string name, string email, CancellationToken ct) =>
        await Send(
            HttpMethod.Post,
            "admin/users",
            HttpStatusCode.Created,
            AgentAccountJson.Create(name, email),
            ct).ConfigureAwait(false);

    /// <summary>Takes away what an agent does not need. Forgejo accepts these limits only for an account that exists.</summary>
    /// <param name="name">The name of the account.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="ForgeException">The forge refuses or does not answer the request.</exception>
    public async Task Limit(string name, CancellationToken ct) =>
        await Send(
            HttpMethod.Patch,
            "admin/users/" + name,
            HttpStatusCode.OK,
            AgentAccountJson.Limits(),
            ct).ConfigureAwait(false);

    /// <summary>Creates an access token, whose value the forge returns only once.</summary>
    /// <param name="name">The name of the account.</param>
    /// <param name="title">The title of the token, which the account can have once.</param>
    /// <param name="scopes">What the token allows, from <see cref="TokenScopes"/>.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>The token.</returns>
    /// <exception cref="ForgeException">The forge refuses the request or its answer holds no token.</exception>
    public async Task<AgentToken> CreateToken(string name, string title, IReadOnlyList<string> scopes, CancellationToken ct)
    {
        var answer = await Send(
            HttpMethod.Post,
            TokensOf(name),
            HttpStatusCode.Created,
            AgentAccountJson.Token(title, scopes),
            ct).ConfigureAwait(false);
        return AgentAccountJson.ReadToken(answer.Content)
            ?? throw new ForgeException($"{Operation} returned an invalid response. Delete the token {title} of {name} at the forge.");
    }

    /// <summary>Deletes an access token.</summary>
    /// <param name="name">The name of the account.</param>
    /// <param name="token">The token.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ForgeException">The forge refuses or does not answer the request.</exception>
    public async Task DeleteToken(string name, AgentToken token, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(token);
        await Send(HttpMethod.Delete, string.Create(CultureInfo.InvariantCulture, $"{TokensOf(name)}/{token.Id}"), HttpStatusCode.NoContent, null, ct).ConfigureAwait(false);
    }

    /// <summary>Disposes the client and its handler.</summary>
    public void Dispose() => _client.Dispose();

    private static string TokensOf(string name) => $"admin/users/{name}/tokens";

    private async Task<ForgeAnswer> Send(HttpMethod method, string path, HttpStatusCode expected, byte[]? body, CancellationToken ct, HttpStatusCode? handled = null)
    {
        var request = new ForgeRequest(method, new Uri(_client.BaseAddress!, path), expected) { Body = body, Handled = handled, FailureDetail = $": {method} {path}." };
        try
        {
            return await _http.Send(_client, request, ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
        {
            throw new ForgeException(exception.Message, exception);
        }
    }
}
