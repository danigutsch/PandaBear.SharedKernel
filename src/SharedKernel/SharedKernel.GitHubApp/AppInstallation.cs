using System.Globalization;
using System.Net;
using System.Text.Json;

namespace SharedKernel.GitHubApp;

/// <summary>Finds the installation of a GitHub App, so that its id does not have to be copied from the settings of GitHub.</summary>
public static class AppInstallation
{
    private const int MaxIssuerLength = 64;
    private const int PageSize = 100;

    /// <summary>
    /// Authenticates as the App and reads its installations. The answer holds the App id too, so the client id of the App is
    /// enough. Only the first 100 installations are read.
    /// </summary>
    /// <param name="client">Sends the request. The caller sets its <c>User-Agent</c>, which GitHub requires.</param>
    /// <param name="issuer">The App id or the client id of the App.</param>
    /// <param name="privateKeyPem">The private key of the App as PEM text.</param>
    /// <param name="installationId">The installation to use, or <see langword="null"/> for the only one.</param>
    /// <param name="time">Tells the issue time of the JSON Web Token.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The App id and the installation id.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException">
    /// The issuer or the key is malformed, GitHub refuses the request or cannot be reached, or the App has no installation, has
    /// not the named one, or has several and none is named. The message names installations by their ids only.
    /// </exception>
    public static async Task<AppCredentials> Find(HttpClient client, string issuer, string privateKeyPem, long? installationId, TimeProvider time, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(issuer);
        ArgumentNullException.ThrowIfNull(privateKeyPem);
        ArgumentNullException.ThrowIfNull(time);
        if (issuer.Length is 0 or > MaxIssuerLength || !issuer.All(static character => char.IsAsciiLetterOrDigit(character) || character == '.'))
        {
            throw Invalid("The App id or client id must have only ASCII letters, digits, and dots.");
        }

        using var key = GitHubAppKey.Parse(privateKeyPem);
        var request = GitHubCall.Request(HttpMethod.Get, string.Create(CultureInfo.InvariantCulture, $"app/installations?per_page={PageSize}"), HttpStatusCode.OK);
        var answer = await GitHubCall.Send(client, "installation lookup", request, AppJwt.Create(key, issuer, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        using var document = JsonText.Parse(answer.Content);
        return Choose(Read(document.RootElement), installationId);
    }

    private static AppCredentials Choose(AppCredentials[] installations, long? installationId) => (installations, installationId) switch
    {
        ([], _) => throw Invalid("The App is not installed on any account. Install it first."),
        (_, { } id) => installations.FirstOrDefault(installation => installation.InstallationId == id)
            ?? throw Invalid($"The App has no installation {id.ToString(CultureInfo.InvariantCulture)}. It has {Ids(installations)}."),
        ([var only], null) => only,
        _ => throw Invalid($"The App has several installations: {Ids(installations)}. Name one of them."),
    };

    private static string Ids(AppCredentials[] installations) =>
        string.Join(", ", installations.Select(static installation => installation.InstallationId.ToString(CultureInfo.InvariantCulture)));

    private static AppCredentials[] Read(JsonElement root) => root.ValueKind is JsonValueKind.Array
        ? [.. root.EnumerateArray().Select(static installation => new AppCredentials(Id(installation, "app_id"), Id(installation, "id")))]
        : throw Malformed();

    private static long Id(JsonElement installation, string name) =>
        JsonText.Find(installation, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt64(out var id) && id > 0 ? id : throw Malformed();

    private static GitHubAppException Malformed() => new("GitHub returned a malformed list of installations.");

    private static GitHubAppException Invalid(string message) => new(message) { Failure = GitHubAppFailure.InvalidInput };
}
