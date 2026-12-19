using System.Net;
using System.Net.Http.Headers;
using SharedKernel.GitHub;

namespace SharedKernel.Repositories.GitHub;

/// <summary>The REST API of one GitHub repository.</summary>
internal sealed class GitHubRepositoryApi
{
    private readonly GitHubConnection _connection;
    private readonly ForgeHttp _http;
    private readonly string _base;

    /// <summary>Creates the API of <paramref name="repository"/>.</summary>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="repository"/> does not name a GitHub repository as <c>owner/name</c>.</exception>
    internal GitHubRepositoryApi(string repository, GitHubConnection connection, string operation, int maxResponseBytes, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(timeProvider);
        if (!GitHubRepositoryName.IsValid(repository))
        {
            throw new InvalidOperationException("--repository must name a GitHub repository as owner/name.");
        }

        var parts = repository.Split('/');
        Repository = repository;
        Owner = parts[0];
        _connection = connection;
        _http = new ForgeHttp(operation, maxResponseBytes, timeProvider, AddHeaders);
        _base = $"https://api.github.com/repos/{Uri.EscapeDataString(parts[0])}/{Uri.EscapeDataString(parts[1])}/";
    }

    /// <summary>Gets the repository, as <c>owner/name</c>.</summary>
    internal string Repository { get; }

    /// <summary>Gets the owner.</summary>
    internal string Owner { get; }

    /// <summary>Creates a request for a path below the repository.</summary>
    internal ForgeRequest Request(HttpMethod method, string path, HttpStatusCode expected) => new(method, new Uri(_base + path), expected);

    /// <summary>Sends a request.</summary>
    internal async Task<ForgeAnswer> Send(ForgeRequest request, CancellationToken cancellationToken) =>
        await _http.Send(_connection.Client, request, cancellationToken).ConfigureAwait(false);

    private static void AddHeaders(HttpRequestHeaders headers)
    {
        headers.Add("X-GitHub-Api-Version", GitHubApiClient.ApiVersion);
        headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
    }
}
