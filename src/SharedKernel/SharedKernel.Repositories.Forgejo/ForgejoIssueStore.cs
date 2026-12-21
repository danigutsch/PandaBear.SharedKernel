using System.Globalization;
using System.Net;
using SharedKernel.Forgejo;

namespace SharedKernel.Repositories.Forgejo;

/// <summary>The issues of a Forgejo repository, through <see href="https://code.forgejo.org/api/swagger">the Forgejo REST API</see>.</summary>
/// <remarks>
/// Forgejo ignores a label that the repository does not have: it lists every issue, and reports success for adding it. This store checks
/// the answers, so a missing label gives an empty list and a failure.
/// </remarks>
public sealed class ForgejoIssueStore : IRepositoryIssueStore
{
    private const string Operation = "Forgejo issues";
    private static readonly ForgeItems Items = new(Operation);
    private readonly ForgejoConnection _connection;
    private readonly Func<ForgeRequest, CancellationToken, Task<ForgeAnswer>> _send;

    /// <summary>Creates the store of the repository of <paramref name="connection"/>.</summary>
    /// <param name="connection">The connection, which the caller disposes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
    public ForgejoIssueStore(ForgejoConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        _connection = connection;
        _send = connection.Sender(Operation, ForgeItems.MaxResponseBytes);
    }

    /// <inheritdoc />
    public string Repository => _connection.Repository;

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="label"/> is blank, <c>.</c> or <c>..</c>, or has a comma.</exception>
    /// <exception cref="InvalidOperationException">Forgejo refuses a request or returns an invalid answer, or there are more than 100 pages.</exception>
    public async Task<IReadOnlyList<RepositoryIssue>> ListOpen(string label, CancellationToken cancellationToken)
    {
        ForgeItems.CheckLabel(label);
        try
        {
            var issues = await ForgejoPager.ReadAll(ReadPage, ForgeItems.MaxPages, $"The issues of {Repository} with the label {label}", cancellationToken).ConfigureAwait(false);
            return [.. issues.OfType<RepositoryIssue>().Where(issue => issue.IsOpen && issue.HasLabel(label))];
        }
        catch (InvalidDataException exception)
        {
            throw new InvalidOperationException(exception.Message, exception);
        }

        async Task<ForgejoPage<RepositoryIssue?>> ReadPage(int page, CancellationToken ct)
        {
            var path = string.Create(
                CultureInfo.InvariantCulture,
                $"issues?state=open&type=issues&labels={Uri.EscapeDataString(label)}&sort=oldest&limit={ForgejoPager.PageSize}&page={page}");
            var answer = await _send(_connection.Request(HttpMethod.Get, path, HttpStatusCode.OK), ct).ConfigureAwait(false);
            return ForgejoPager.Page(Items.Issues(answer.Content), answer.Headers);
        }
    }

    /// <inheritdoc />
    public async Task<RepositoryIssue?> Find(long number, CancellationToken cancellationToken)
    {
        var request = _connection.Request(HttpMethod.Get, Path(number), HttpStatusCode.OK) with { Handled = HttpStatusCode.NotFound };
        var answer = await _send(request, cancellationToken).ConfigureAwait(false);
        return answer.Status == HttpStatusCode.NotFound ? null : Items.Issue(answer.Content);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="body"/> is blank.</exception>
    public async Task Comment(long number, string body, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(body);
        var request = _connection.Request(HttpMethod.Post, Path(number) + "/comments", HttpStatusCode.Created) with { Body = ForgeItems.Json(writer => writer.WriteString("body", body)) };
        await _send(request, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="label"/> is blank, <c>.</c> or <c>..</c>, or has a comma.</exception>
    /// <exception cref="InvalidOperationException">Forgejo refuses the request, or the repository does not have the label.</exception>
    public async Task AddLabel(long number, string label, CancellationToken cancellationToken)
    {
        ForgeItems.CheckLabel(label);
        await _send(_connection.Request(HttpMethod.Post, Path(number) + "/labels", HttpStatusCode.OK) with { Body = ForgeItems.LabelBody(label) }, cancellationToken).ConfigureAwait(false);
        if (await Find(number, cancellationToken).ConfigureAwait(false) is not { } issue || !issue.HasLabel(label))
        {
            throw new InvalidOperationException($"Forgejo did not add the label {label}. Check that {Repository} has it.");
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="label"/> is blank, <c>.</c> or <c>..</c>, or has a comma.</exception>
    public async Task RemoveLabel(long number, string label, CancellationToken cancellationToken)
    {
        ForgeItems.CheckLabel(label);

        // WHY: 422 means that the repository does not have the label, so the issue does not either.
        var request = _connection.Request(HttpMethod.Delete, $"{Path(number)}/labels/{Uri.EscapeDataString(label)}", HttpStatusCode.NoContent) with { Handled = HttpStatusCode.UnprocessableEntity };
        await _send(request, cancellationToken).ConfigureAwait(false);
    }

    private static string Path(long number) => string.Create(CultureInfo.InvariantCulture, $"issues/{number}");
}
