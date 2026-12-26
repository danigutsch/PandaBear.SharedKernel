using System.Globalization;
using System.Net;
using System.Text.Json;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// An in-memory Forgejo instance with one pull request and the issues that a test gives it. It answers 404 for
/// everything else and records which repository, item and credential each request named.
/// </summary>
internal sealed class ClosingIssueForge : HttpMessageHandler
{
    /// <summary>The token that the pull request's repository accepts.</summary>
    public const string Token = "disposable-fixture";

    private readonly Dictionary<string, Func<HttpResponseMessage>> _answers = new(StringComparer.Ordinal);
    private readonly List<string> _requests = [];

    /// <summary>Gets the requests so far: the repository, <c>issue</c> or <c>pull</c> with the number, and <c>token</c> or <c>anonymous</c>, joined by slashes.</summary>
    public IReadOnlyList<string> Requests => _requests;

    /// <summary>Gets or sets the exception that every request fails with, or <see langword="null"/>.</summary>
    public HttpRequestException? TransportFailure { get; set; }

    /// <summary>Sets the answer for an item of a repository.</summary>
    /// <param name="repository">The repository, as <c>owner/name</c>.</param>
    /// <param name="resource"><c>pulls</c> or <c>issues</c>.</param>
    /// <param name="number">The number in the request.</param>
    /// <param name="status">The status of the answer.</param>
    /// <param name="json">The content of the answer.</param>
    public void Answer(string repository, string resource, long number, HttpStatusCode status, string json) =>
        _answers[Key(repository, resource, number.ToString(CultureInfo.InvariantCulture))] = () => HttpResponseFactory.Json(json, status);

    /// <summary>Returns the JSON of an issue as Forgejo answers it.</summary>
    /// <param name="number">The number in the answer.</param>
    /// <param name="state"><c>open</c> or <c>closed</c>.</param>
    /// <param name="isPullRequest">Whether the number belongs to a pull request.</param>
    /// <param name="labels">The names of its labels.</param>
    public static string IssueJson(long number, string state, bool isPullRequest, IReadOnlyList<string> labels) => JsonSerializer.Serialize(
        new Dictionary<string, object?>
        {
            ["number"] = number,
            ["state"] = state,
            ["title"] = "Fixture issue",
            ["labels"] = labels.Select(static label => new Dictionary<string, object?> { ["id"] = 1, ["name"] = label }).ToArray(),
            ["pull_request"] = isPullRequest ? new Dictionary<string, object?> { ["merged"] = false } : null,
        });

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request.Method != HttpMethod.Get
            || request.RequestUri!.AbsolutePath.Split('/') is not ["", "api", "v1", "repos", var owner, var name, var resource, var number]
            || request.RequestUri.Query.Length > 0)
        {
            throw new InvalidOperationException("The check sent a request that is not a read of one pull request or issue.");
        }

        var authorization = request.Headers.Authorization?.ToString();
        var credential = authorization switch
        {
            null => "anonymous",
            "token " + Token => "token",
            _ => "unexpected",
        };
        _requests.Add($"{owner}/{name}/{(resource == "pulls" ? "pull" : "issue")}-{number}/{credential}");
        if (TransportFailure is not null)
        {
            throw TransportFailure;
        }

        return Task.FromResult(_answers.TryGetValue(Key($"{owner}/{name}", resource, number), out var answer)
            ? answer()
            : HttpResponseFactory.Json("""{"message":"not found"}""", HttpStatusCode.NotFound));
    }

    private static string Key(string repository, string resource, string number) => $"{repository}/{resource}/{number}";
}
