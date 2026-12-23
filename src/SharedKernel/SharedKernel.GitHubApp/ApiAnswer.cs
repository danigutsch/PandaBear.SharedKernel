using System.Net;
using System.Text.Json;

namespace SharedKernel.GitHubApp;

/// <summary>An accepted answer of the GitHub API.</summary>
/// <param name="Status">The status code.</param>
/// <param name="Content">The body, which may be empty.</param>
internal sealed record ApiAnswer(HttpStatusCode Status, byte[] Content)
{
    /// <summary>Parses the body.</summary>
    /// <exception cref="GitHubAppException">The body is not JSON.</exception>
    internal JsonDocument Json()
    {
        try
        {
            return JsonDocument.Parse(Content);
        }
        catch (JsonException)
        {
            throw new GitHubAppException("GitHub returned a malformed response.");
        }
    }
}
