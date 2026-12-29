using System.Globalization;
using System.Net;

namespace SharedKernel.GitHubApp;

/// <summary>Mints the short-lived token of a GitHub App installation.</summary>
public static class InstallationToken
{
    /// <summary>
    /// Authenticates as the App with a JSON Web Token issued one minute in the past and valid for nine, and requests an
    /// installation token that carries only <paramref name="permissions"/>, even if the App is later granted more.
    /// </summary>
    /// <param name="client">Sends the request. The caller sets its <c>User-Agent</c>, which GitHub requires.</param>
    /// <param name="identity">The App, its installation, and its private key.</param>
    /// <param name="permissions">The permissions of the token, from <see cref="TokenPermissions.Parse"/>; at least one.</param>
    /// <param name="time">Tells the issue time of the JSON Web Token.</param>
    /// <param name="repositories">The names, without owner, of the repositories that the token may reach, or <see langword="null"/> for every repository of the installation.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The token. Write it to a file or a pipe, never to an argument, a log, or a message.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="permissions"/> is empty.</exception>
    /// <exception cref="GitHubAppException">GitHub refuses the request, answers something other than a token, or cannot be reached.</exception>
    public static async Task<string> Mint(HttpClient client, AppIdentity identity, IReadOnlyDictionary<string, string> permissions, TimeProvider time, IReadOnlyList<string>? repositories, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(permissions);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentOutOfRangeException.ThrowIfZero(permissions.Count);

        var jwt = AppJwt.Create(identity.Key, identity.Credentials.AppId.ToString(CultureInfo.InvariantCulture), time.GetUtcNow());
        var request = GitHubCall.Request(HttpMethod.Post, $"app/installations/{identity.Credentials.InstallationId}/access_tokens", HttpStatusCode.Created, Body(permissions, repositories));
        var answer = await GitHubCall.Send(client, "token minting", request, jwt, cancellationToken).ConfigureAwait(false);
        using var document = JsonText.Parse(answer.Content);
        return JsonText.FindString(document.RootElement, "token") is { } token && !string.IsNullOrWhiteSpace(token)
            ? token
            : throw new GitHubAppException("GitHub returned no installation token.");
    }

    private static byte[] Body(IReadOnlyDictionary<string, string> permissions, IReadOnlyList<string>? repositories) =>
        JsonText.Write(writer =>
        {
            writer.WriteStartObject();
            if (repositories is not null)
            {
                writer.WriteStartArray("repositories");
                foreach (var repository in repositories)
                {
                    writer.WriteStringValue(repository);
                }

                writer.WriteEndArray();
            }

            writer.WriteStartObject("permissions");
            foreach (var (name, level) in permissions)
            {
                writer.WriteString(name, level);
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        });
}
