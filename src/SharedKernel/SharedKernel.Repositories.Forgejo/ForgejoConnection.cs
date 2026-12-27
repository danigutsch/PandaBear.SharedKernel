using System.Net;
using System.Net.Http.Headers;
using SharedKernel.Forge;
using SharedKernel.Forgejo;

namespace SharedKernel.Repositories.Forgejo;

/// <summary>The REST API of a Forgejo repository for one account. The stores of this package send their requests through it.</summary>
public sealed class ForgejoConnection : IDisposable
{
    private readonly HttpClient _client;
    private readonly TimeProvider _timeProvider;
    private readonly string _path;

    /// <summary>Creates a connection to <paramref name="repository"/> on <paramref name="server"/>.</summary>
    /// <param name="handler">Sends the requests; the connection disposes it. It should refuse redirects, so the token never reaches another address.</param>
    /// <param name="server">The HTTPS address of the Forgejo instance, such as <c>https://codeberg.org</c>.</param>
    /// <param name="repository">The repository, as <c>owner/name</c>.</param>
    /// <param name="userAgent">Names the caller, such as <c>my-tool/1.0</c>.</param>
    /// <param name="token">The access token, which writing requires, or <see langword="null"/> to read a public repository anonymously.</param>
    /// <exception cref="ArgumentNullException"><paramref name="handler"/>, <paramref name="server"/>, <paramref name="repository"/>, or <paramref name="userAgent"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="repository"/> is not <c>owner/name</c>, <paramref name="server"/> is not an absolute HTTPS address without user information, a query, or a fragment, or <paramref name="token"/> is empty or white-space.</exception>
    public ForgejoConnection(HttpMessageHandler handler, Uri server, string repository, ProductInfoHeaderValue userAgent, string? token)
        : this(handler, server, repository, userAgent, token, TimeProvider.System)
    {
    }

    /// <summary>Creates the connection with an explicit time source for the request timeout.</summary>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="repository"/>, <paramref name="server"/>, or <paramref name="token"/> is not valid.</exception>
    internal ForgejoConnection(HttpMessageHandler handler, Uri server, string repository, ProductInfoHeaderValue userAgent, string? token, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(userAgent);
        ArgumentNullException.ThrowIfNull(timeProvider);
        var (owner, name) = RepositoryName.Parse(repository, nameof(repository));

        Repository = repository;
        _path = $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/";
        _timeProvider = timeProvider;
        _client = ForgejoApiClient.Create(handler, server, userAgent, token);
        _client.Timeout = Timeout.InfiniteTimeSpan;
    }

    /// <summary>Gets the repository, as <c>owner/name</c>.</summary>
    public string Repository { get; }

    /// <summary>Disposes the client and its handler.</summary>
    public void Dispose() => _client.Dispose();

    /// <summary>Creates a request for a path below the repository.</summary>
    internal ForgeRequest Request(HttpMethod method, string path, HttpStatusCode expected) => new(method, new Uri(_client.BaseAddress!, _path + path), expected);

    /// <summary>Creates the sender for an operation.</summary>
    internal Func<ForgeRequest, CancellationToken, Task<ForgeAnswer>> Sender(string operation, int maxResponseBytes)
    {
        var http = new ForgeHttp(operation, maxResponseBytes, _timeProvider);
        return async (request, cancellationToken) => await http.Send(_client, request, cancellationToken).ConfigureAwait(false);
    }
}
