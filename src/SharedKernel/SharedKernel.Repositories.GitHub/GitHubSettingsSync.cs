using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Repositories.GitHub;

/// <summary>
/// Sets how a GitHub repository merges and what its default branch requires, through the
/// <see href="https://docs.github.com/rest/repos/repos">repository</see> and
/// <see href="https://docs.github.com/rest/repos/rules">ruleset</see> APIs. Rules and bypass actors that are not configured are kept.
/// </summary>
public static class GitHubSettingsSync
{
    private const int MaxResponseBytes = 1024 * 1024;

    /// <summary>
    /// Compares the repository with the <c>branchProtection</c> section under <paramref name="rootPath"/> and writes a line for
    /// each difference, which <paramref name="force"/> also removes.
    /// </summary>
    /// <param name="rootPath">The repository root that holds the consumer configuration.</param>
    /// <param name="repository">The repository, as <c>owner/name</c>.</param>
    /// <param name="connection">The GitHub connection, which the caller disposes.</param>
    /// <param name="force">Whether to write the changes instead of previewing them.</param>
    /// <param name="output">The writer that receives the lines.</param>
    /// <param name="ct">The token that cancels the operation.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The configuration is invalid, or GitHub rejects a request or returns an invalid response.</exception>
    /// <exception cref="TimeoutException">GitHub does not answer a request within the request timeout.</exception>
    public static async Task Run(string rootPath, string repository, GitHubConnection connection, bool force, TextWriter output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(output);
        var protection = await BranchProtection.Read(rootPath, ct).ConfigureAwait(false);
        var api = new GitHubRepositoryApi(repository, connection, "GitHub settings sync", MaxResponseBytes, TimeProvider.System);
        await SyncMerging(api, force, output, ct).ConfigureAwait(false);
        await SyncRuleset(api, protection, force, output, ct).ConfigureAwait(false);
    }

    private static async Task SyncMerging(GitHubRepositoryApi api, bool force, TextWriter output, CancellationToken ct)
    {
        var current = await Read<JsonObject>(api, api.RepositoryRequest(HttpMethod.Get), ct).ConfigureAwait(false);
        var desired = GitHubRulesetPlan.Merging();
        if (GitHubRulesetPlan.Covers(current, desired))
        {
            await Report(output, $"{api.Repository}: the merge settings are current.", ct).ConfigureAwait(false);
            return;
        }

        if (force)
        {
            _ = await api.Send(api.RepositoryRequest(HttpMethod.Patch) with { Body = Body(desired) }, ct).ConfigureAwait(false);
        }

        await Report(output, (force ? "Updated" : "preview: would update") + " the merge settings: squash only, with the title and text of the pull request, and delete merged branches.", ct).ConfigureAwait(false);
    }

    private static async Task SyncRuleset(GitHubRepositoryApi api, BranchProtection protection, bool force, TextWriter output, CancellationToken ct)
    {
        var id = await FindRuleset(api, ct).ConfigureAwait(false);
        var path = id is { } existing ? string.Create(CultureInfo.InvariantCulture, $"rulesets/{existing}") : "rulesets";
        var current = id is null ? null : await Read<JsonObject>(api, api.Request(HttpMethod.Get, path, HttpStatusCode.OK), ct).ConfigureAwait(false);
        if (current is not null && !GitHubRulesetPlan.CoversOnlyDefaultBranch(current))
        {
            throw new InvalidOperationException(
                $"The ruleset {GitHubRulesetPlan.Name} of {api.Repository} covers something else than the default branch, which would lose its protection. Rename that ruleset, then rerun the sync.");
        }

        var desired = GitHubRulesetPlan.Ruleset(protection, current);
        var changes = GitHubRulesetPlan.Changes(current, desired);
        if (current is not null && changes.Count == 0)
        {
            await Report(output, $"{api.Repository}: the ruleset {GitHubRulesetPlan.Name} is current.", ct).ConfigureAwait(false);
            return;
        }

        if (force)
        {
            var request = current is null ? api.Request(HttpMethod.Post, path, HttpStatusCode.Created) : api.Request(HttpMethod.Put, path, HttpStatusCode.OK);
            _ = await api.Send(request with { Body = Body(desired) }, ct).ConfigureAwait(false);
        }

        var verb = (current is null, force) switch
        {
            (true, true) => "Created",
            (true, false) => "preview: would create",
            (false, true) => "Updated",
            (false, false) => "preview: would update",
        };
        await Report(output, $"{verb} the ruleset {GitHubRulesetPlan.Name}: {string.Join(", ", changes)}.", ct).ConfigureAwait(false);
    }

    /// <summary>Returns the ID of the ruleset that the repository itself has under the name, or <see langword="null"/>.</summary>
    private static async Task<long?> FindRuleset(GitHubRepositoryApi api, CancellationToken ct)
    {
        var rulesets = await Read<JsonArray>(api, api.Request(HttpMethod.Get, "rulesets?includes_parents=false&per_page=100", HttpStatusCode.OK), ct).ConfigureAwait(false);
        var found = rulesets.OfType<JsonObject>().FirstOrDefault(static ruleset => GitHubRulesetPlan.Text(ruleset["name"]) == GitHubRulesetPlan.Name);
        if (found is null)
        {
            return null;
        }

        return found["id"] is JsonValue value && value.TryGetValue<long>(out var id) ? id : throw InvalidResponse();
    }

    private static async Task<T> Read<T>(GitHubRepositoryApi api, ForgeRequest request, CancellationToken ct)
        where T : JsonNode
    {
        var answer = await api.Send(request, ct).ConfigureAwait(false);
        try
        {
            return JsonNode.Parse(answer.Content, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }) as T ?? throw InvalidResponse();
        }
        catch (JsonException)
        {
            throw InvalidResponse();
        }
    }

    private static byte[] Body(JsonObject content) => Encoding.UTF8.GetBytes(content.ToJsonString());

    private static async Task Report(TextWriter output, string line, CancellationToken ct) => await output.WriteLineAsync(line.AsMemory(), ct).ConfigureAwait(false);

    private static InvalidOperationException InvalidResponse() => new("GitHub settings sync returned an invalid response.");
}
