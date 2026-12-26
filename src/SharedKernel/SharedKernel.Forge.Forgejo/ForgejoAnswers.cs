using System.Text.Json;

namespace SharedKernel.Forge.Forgejo;

/// <summary>Reads the parts of Forgejo's answers that the merge train uses.</summary>
internal static class ForgejoAnswers
{
    /// <summary>Reads a page of open pull requests.</summary>
    public static List<OpenPullRequest> PullRequests(JsonElement root) => [.. root.EnumerateArray().Select(static item => new OpenPullRequest(
        item.GetProperty("number").GetInt64(),
        Text(item, "title"),
        OptionalText(item, "body") ?? string.Empty,
        Text(item.GetProperty("head"), "ref"),
        Text(item.GetProperty("head"), "sha"),
        Text(item.GetProperty("base"), "ref"),
        item.GetProperty("mergeable").GetBoolean(),
        FromFork(item.GetProperty("head"), item.GetProperty("base")),
        item.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True,
        Topic(item)))];

    // Forgejo shows the topic of a pull request without a branch as the label of its head, prefixed with the login of its author.
    private static string? Topic(JsonElement item)
    {
        var head = item.GetProperty("head");
        if (!Text(head, "ref").StartsWith("refs/pull/", StringComparison.Ordinal)
            || OptionalText(head, "label") is not { } label
            || !item.TryGetProperty("user", out var user) || user.ValueKind != JsonValueKind.Object
            || OptionalText(user, "login") is not { Length: > 0 } login)
        {
            return null;
        }

        var prefix = login + "/";
        return label.StartsWith(prefix, StringComparison.Ordinal) && label.Length > prefix.Length ? label[prefix.Length..] : null;
    }

    // A head whose repository is gone, or cannot be told, counts as another repository.
    private static bool FromFork(JsonElement head, JsonElement @base) =>
        !head.TryGetProperty("repo_id", out var headRepository) || headRepository.ValueKind != JsonValueKind.Number
        || !@base.TryGetProperty("repo_id", out var baseRepository) || baseRepository.ValueKind != JsonValueKind.Number
        || headRepository.GetInt64() != baseRepository.GetInt64();

    /// <summary>Reads what became of a pull request.</summary>
    public static PullRequestOutcome Outcome(JsonElement item) => new(
        Text(item, "state") == "open",
        item.GetProperty("merged").GetBoolean(),
        Text(item.GetProperty("head"), "sha"));

    /// <summary>Reads the statuses of a combined status.</summary>
    public static List<CommitCheck> Checks(JsonElement root) =>
        root.TryGetProperty("statuses", out var statuses) && statuses.ValueKind == JsonValueKind.Array
            ? [.. statuses.EnumerateArray().Select(static status => new CommitCheck(Text(status, "context"), Text(status, "status"), OptionalText(status, "target_url")))]
            : [];

    /// <summary>Reads a branch and the checks that its protection requires.</summary>
    public static ForgeBranch Branch(JsonElement root)
    {
        var required = root.TryGetProperty("enable_status_check", out var enabled) && enabled.ValueKind == JsonValueKind.True
            && root.TryGetProperty("status_check_contexts", out var contexts) && contexts.ValueKind == JsonValueKind.Array
                ? contexts.EnumerateArray().Select(static context => context.GetString() ?? throw new FormatException("status_check_contexts")).ToArray()
                : [];
        return new ForgeBranch(Text(root.GetProperty("commit"), "id"), required);
    }

    /// <summary>Reads a page of action tasks and the number of tasks that the forge has.</summary>
    public static (List<ActionTask> Tasks, long? Total) Tasks(JsonElement root)
    {
        List<ActionTask> tasks = root.TryGetProperty("workflow_runs", out var runs) && runs.ValueKind == JsonValueKind.Array
            ? [.. runs.EnumerateArray().Select(static run => new ActionTask(run.GetProperty("run_number").GetInt64(), Text(run, "head_sha"), Text(run, "status")))]
            : [];
        long? total = root.TryGetProperty("total_count", out var count) && count.ValueKind == JsonValueKind.Number ? count.GetInt64() : null;
        return (tasks, total);
    }

    /// <summary>Writes a JSON object.</summary>
    public static byte[] Json(Action<Utf8JsonWriter> write)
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

    private static string Text(JsonElement item, string property) =>
        item.GetProperty(property).GetString() ?? throw new FormatException(property);

    private static string? OptionalText(JsonElement item, string property) =>
        item.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
