using System.Text.Json;

namespace SharedKernel.Repositories;

/// <summary>Reads and writes the JSON of issues and pull requests, which Forgejo keeps in the form of GitHub.</summary>
/// <param name="operation">What the requests are for; it starts every message.</param>
internal sealed class ForgeItems(string operation)
{
    /// <summary>The largest answer with a page of issues: 50 bodies of the 65,536 characters that GitHub allows.</summary>
    internal const int MaxResponseBytes = 16 * 1024 * 1024;

    /// <summary>The number of issues or pull requests on a page.</summary>
    internal const int PageSize = 50;

    /// <summary>The most pages that are read before a list counts as too long.</summary>
    internal const int MaxPages = 100;

    /// <summary>Refuses a label name that would change the meaning of a request.</summary>
    /// <exception cref="ArgumentException">The name is blank, has a comma, which separates names, or is a relative path segment.</exception>
    internal static void CheckLabel(string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        if (label is "." or ".." || label.Contains(',', StringComparison.Ordinal))
        {
            throw new ArgumentException("A label name cannot be '.' or '..' or have a comma.", nameof(label));
        }
    }

    /// <summary>Writes a JSON object.</summary>
    internal static byte[] Json(Action<Utf8JsonWriter> write)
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

    /// <summary>Writes the body that adds a label to an issue.</summary>
    internal static byte[] LabelBody(string label) => Json(writer =>
    {
        writer.WriteStartArray("labels");
        writer.WriteStringValue(label);
        writer.WriteEndArray();
    });

    /// <summary>Reads a list; the entry of a pull request in a list of issues is <see langword="null"/>.</summary>
    internal List<RepositoryIssue?> Issues(byte[] content) => Read(content, static root => root.EnumerateArray().Select(Issue).ToList());

    /// <summary>Reads an issue, or returns <see langword="null"/> for a pull request.</summary>
    internal RepositoryIssue? Issue(byte[] content) => Read(content, Issue);

    /// <summary>Reads a list of pull requests, each with the repository of its branch, or <see langword="null"/> when that was deleted.</summary>
    internal List<(RepositoryPullRequest PullRequest, string? HeadRepository)> PullRequests(byte[] content) =>
        Read(content, static root => root.EnumerateArray().Select(static item => (PullRequest(item), HeadRepository(item))).ToList());

    /// <summary>Reads a pull request.</summary>
    internal RepositoryPullRequest PullRequest(byte[] content) => Read(content, PullRequest);

    /// <summary>Reads the number of a pull request and whether the answer says that it is a draft.</summary>
    internal (long Number, bool IsDraft) DraftState(byte[] content) => Read(content, static root =>
        (root.GetProperty("number").GetInt64(), root.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True));

    private static RepositoryIssue? Issue(JsonElement item) =>
        item.TryGetProperty("pull_request", out var pullRequest) && pullRequest.ValueKind != JsonValueKind.Null
            ? null
            : new RepositoryIssue(
                item.GetProperty("number").GetInt64(),
                Text(item, "title"),
                item.GetProperty("body").GetString() ?? string.Empty,
                item.GetProperty("user") is { ValueKind: not JsonValueKind.Null } user ? Text(user, "login") : string.Empty,
                [.. item.GetProperty("labels").EnumerateArray().Select(static label => Text(label, "name"))],
                Text(item, "state") == "open",
                new Uri(Text(item, "html_url"), UriKind.Absolute));

    private static RepositoryPullRequest PullRequest(JsonElement item) => new(
        item.GetProperty("number").GetInt64(),
        Text(item, "title"),
        Text(item.GetProperty("head"), "ref"),
        Text(item.GetProperty("base"), "ref"),
        item.GetProperty("draft").GetBoolean(),
        new Uri(Text(item, "html_url"), UriKind.Absolute));

    private static string? HeadRepository(JsonElement item) =>
        item.GetProperty("head").GetProperty("repo") is { ValueKind: not JsonValueKind.Null } repository ? Text(repository, "full_name") : null;

    private static string Text(JsonElement item, string property) =>
        item.GetProperty(property).GetString() ?? throw new FormatException(property);

    private T Read<T>(byte[] content, Func<JsonElement, T> read)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            return read(document.RootElement);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            // The exception can quote the answer, so it is dropped.
            throw new InvalidOperationException($"{operation} returned an invalid response.");
        }
    }
}
