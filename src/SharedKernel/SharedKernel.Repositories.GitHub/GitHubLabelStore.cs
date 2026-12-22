using System.Globalization;
using System.Net;
using System.Text.Json;

namespace SharedKernel.Repositories.GitHub;

/// <summary>
/// The labels of a GitHub repository, read and written through the
/// <see href="https://docs.github.com/rest/issues/labels">REST labels API</see>.
/// </summary>
public sealed class GitHubLabelStore : IRepositoryLabelStore
{
    private const int MaxResponseBytes = 1024 * 1024;
    private const int PageSize = 100;
    private const int MaxPages = 100;
    private readonly GitHubRepositoryApi _api;

    /// <summary>Creates the store for <paramref name="repository"/> that sends its requests through <paramref name="connection"/>.</summary>
    /// <param name="repository">The repository, as <c>owner/name</c>.</param>
    /// <param name="connection">The GitHub connection, which the caller disposes.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="repository"/> or <paramref name="connection"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="repository"/> does not name a GitHub repository as <c>owner/name</c>.</exception>
    public GitHubLabelStore(string repository, GitHubConnection connection)
        : this(repository, connection, TimeProvider.System)
    {
    }

    /// <summary>Creates the store with an explicit time source for the request timeout.</summary>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="repository"/> does not name a GitHub repository as <c>owner/name</c>.</exception>
    internal GitHubLabelStore(string repository, GitHubConnection connection, TimeProvider timeProvider)
    {
        _api = new GitHubRepositoryApi(repository, connection, "GitHub label sync", MaxResponseBytes, timeProvider);
    }

    /// <inheritdoc />
    public string Repository => _api.Repository;

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">No token is available, or GitHub rejects the request or returns an invalid response.</exception>
    /// <exception cref="TimeoutException">GitHub does not answer a request within the request timeout.</exception>
    public async Task<IReadOnlyList<RepositoryLabel>> List(CancellationToken cancellationToken)
    {
        var labels = await ReadLabels(cancellationToken).ConfigureAwait(false);
        return [.. labels.Values];
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="label"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No token is available, or GitHub rejects the request.</exception>
    /// <exception cref="TimeoutException">GitHub does not answer within the request timeout.</exception>
    public async Task Create(RepositoryLabel label, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(label);
        await Write(_api.Request(HttpMethod.Post, "labels", HttpStatusCode.Created), label, "name", cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="currentName"/> or <paramref name="label"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No token is available, or GitHub rejects the request.</exception>
    /// <exception cref="TimeoutException">GitHub does not answer within the request timeout.</exception>
    public async Task Update(string currentName, RepositoryLabel label, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(currentName);
        ArgumentNullException.ThrowIfNull(label);
        await Write(_api.Request(HttpMethod.Patch, "labels/" + Uri.EscapeDataString(currentName), HttpStatusCode.OK), label, "new_name", cancellationToken).ConfigureAwait(false);
    }

    private async Task<Dictionary<string, RepositoryLabel>> ReadLabels(CancellationToken cancellationToken)
    {
        Dictionary<string, RepositoryLabel> labels = new(StringComparer.OrdinalIgnoreCase);
        for (var page = 1; page <= MaxPages; page++)
        {
            var request = _api.Request(HttpMethod.Get, string.Create(CultureInfo.InvariantCulture, $"labels?per_page={PageSize}&page={page}"), HttpStatusCode.OK);
            var answer = await _api.Send(request, cancellationToken).ConfigureAwait(false);
            if (ReadPage(answer.Content, labels) < PageSize)
            {
                return labels;
            }
        }

        throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"GitHub label sync reads at most {MaxPages * PageSize} repository labels."));
    }

    private static int ReadPage(byte[] content, Dictionary<string, RepositoryLabel> labels)
    {
        try
        {
            using var document = JsonDocument.Parse(content, new JsonDocumentOptions { AllowDuplicateProperties = false });
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw InvalidResponse();
            }

            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object
                    || !element.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String
                    || !element.TryGetProperty("color", out var color) || color.ValueKind != JsonValueKind.String
                    || !element.TryGetProperty("description", out var description) || description.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
                {
                    throw InvalidResponse();
                }

                var label = new RepositoryLabel(name.GetString()!, color.GetString()!, description.GetString() ?? string.Empty);
                labels.TryAdd(label.Name, label);
            }

            return document.RootElement.GetArrayLength();
        }
        catch (JsonException)
        {
            throw InvalidResponse();
        }
    }

    private async Task Write(ForgeRequest request, RepositoryLabel label, string nameProperty, CancellationToken cancellationToken)
    {
        var body = ForgeItems.Json(writer =>
        {
            writer.WriteString(nameProperty, label.Name);
            writer.WriteString("color", label.Color);
            writer.WriteString("description", label.Description);
        });
        await _api.Send(request with { Body = body, FailureDetail = $" for label {label.Name}. Rerun the sync after fixing the cause." }, cancellationToken).ConfigureAwait(false);
    }

    private static InvalidOperationException InvalidResponse() => new("GitHub label sync returned an invalid label response.");
}
