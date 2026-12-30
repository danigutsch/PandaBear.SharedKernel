using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace SharedKernel.GitHubApp;

/// <summary>
/// Proves against the live service that the App's commits are verified: it publishes an addition that carries a
/// <c>Co-authored-by</c> trailer and then a rename to a scratch branch, through the same code as <see cref="BranchPublisher"/>,
/// merges a second scratch branch into it through the same code as <see cref="BranchMerger"/>, reads back each commit's
/// signature, author, and committer, and removes the branches even when a step fails. A pass says nothing about the
/// rules of the default branch. It covers no file modes: <see cref="BranchPublisher"/> checks the signature of each such commit itself.
/// </summary>
public sealed class LiveVerifier
{
    private const string TrailerName = "GitHub App proof";
    private const string TrailerEmail = "github-app-proof@users.noreply.github.com";

    private const string TipQuery = "query($o:String!,$n:String!){repository(owner:$o,name:$n){defaultBranchRef{target{oid}}}}";

    private const string FactsQuery = "query($o:String!,$n:String!,$id:GitObjectID!){repository(owner:$o,name:$n){object(oid:$id){... on Commit{oid"
        + " signature{state isValid wasSignedByGitHub signer{login}}"
        + " author{user{login}} committer{name email}"
        + " authors(first:5){nodes{email}}}}}}";

    private static readonly byte[] Content = Encoding.UTF8.GetBytes("proof\n");

    private readonly HttpClient _client;
    private readonly string _token;
    private readonly string _repository;

    /// <summary>Creates a verifier for one repository.</summary>
    /// <param name="client">Sends the requests. The caller sets its <c>User-Agent</c>.</param>
    /// <param name="token">An installation token for the repository with <c>contents: write</c>.</param>
    /// <param name="repository">The repository as <c>owner/name</c>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or white space.</exception>
    /// <exception cref="GitHubAppException"><paramref name="repository"/> is not a valid repository name.</exception>
    public LiveVerifier(HttpClient client, string token, string repository)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        _repository = BranchTarget.Create(repository, "proof").Repository;
        _client = client;
        _token = token;
    }

    /// <summary>
    /// Gets the longest time that the removal of the scratch branches takes after a run is canceled: four requests of
    /// at most 30 seconds each. The publisher removes a branch whose first commit failed with a repository lookup and
    /// a reference update, and the run then deletes each of the two branches. The removal does not observe the
    /// canceled token.
    /// </summary>
    public static TimeSpan CleanupTime => TimeSpan.FromSeconds(120);

    /// <summary>Returns the name of the scratch branch for a time: <c>proof/github-app-yyyyMMdd-HHmmss</c>.</summary>
    /// <param name="now">The current time.</param>
    public static string BranchName(DateTimeOffset now) => "proof/github-app-" + Stamp(now);

    /// <summary>Returns the name of the second scratch branch for a time: <c>proof/github-app-side-yyyyMMdd-HHmmss</c>.</summary>
    /// <param name="now">The current time.</param>
    public static string SideBranchName(DateTimeOffset now) => "proof/github-app-side-" + Stamp(now);

    /// <summary>Runs the check.</summary>
    /// <param name="now">The current time, which names the scratch branch and the proof files.</param>
    /// <param name="keep">Whether to leave the scratch branches in place.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The facts of the two published commits and the merge commit. It does not throw for a commit that differs; <see cref="LiveVerification.Passed"/> says.</returns>
    /// <exception cref="PublishFailedException">A step failed; the branches were removed unless <paramref name="keep"/> is set.</exception>
    /// <exception cref="GitHubAppException">GitHub refuses a request or answers something unexpected.</exception>
    public async Task<LiveVerification> Run(DateTimeOffset now, bool keep, CancellationToken cancellationToken)
    {
        var branch = BranchName(now);
        var baseId = await DefaultBranchTip(cancellationToken).ConfigureAwait(false);
        var publisher = new BranchPublisher(_client, _token, BranchTarget.Create(_repository, branch));
        try
        {
            var published = await publisher.Publish(baseId, Commits(Stamp(now)), static (_, _) => Task.FromResult(Content), cancellationToken).ConfigureAwait(false);
            var side = SideBranchName(now);
            var merge = await MergeSide((branch, side), baseId, published[^1].RemoteId, Stamp(now), keep, cancellationToken).ConfigureAwait(false);
            var facts = new List<CommitFacts>();
            foreach (var id in published.Select(static commit => commit.RemoteId).Append(merge))
            {
                facts.Add(await ReadFacts(id, cancellationToken).ConfigureAwait(false));
            }

            return new LiveVerification(branch, keep, facts) { SideBranch = side };
        }
        finally
        {
            if (!keep)
            {
                await publisher.DeleteBranch(CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Publishes one commit to the second scratch branch at the base commit, merges it into the first, and returns the id of the merge commit.</summary>
    private async Task<string> MergeSide((string Branch, string Side) branches, string baseId, string tip, string stamp, bool keep, CancellationToken cancellationToken)
    {
        var (branch, side) = branches;
        var publisher = new BranchPublisher(_client, _token, BranchTarget.Create(_repository, side));
        PlannedCommit[] commits = [new("side", "chore(proof): add a file to merge through the API", "Scratch commit.", [new FileChange($".proof/{stamp}/side.txt", "content")])];
        try
        {
            var published = await publisher.Publish(baseId, commits, static (_, _) => Task.FromResult(Content), cancellationToken).ConfigureAwait(false);
            var merged = await new BranchMerger(_client, _token, BranchTarget.Create(_repository, branch)).Merge(side, tip, published[0].RemoteId, cancellationToken).ConfigureAwait(false);
            return merged?.Id ?? throw new GitHubAppException("GitHub reported nothing to merge for the scratch branches.");
        }
        finally
        {
            if (!keep)
            {
                await publisher.DeleteBranch(CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private static string Stamp(DateTimeOffset now) => now.UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

    private static PlannedCommit[] Commits(string stamp)
    {
        var one = $".proof/{stamp}/one.txt";
        var two = $".proof/{stamp}/two.txt";
        return
        [
            new("addition", "chore(proof): add a file through the API", $"Scratch commit; removed with the branch.\n\nCo-authored-by: {TrailerName} <{TrailerEmail}>", [new FileChange(one, "content")]),
            new("rename", "chore(proof): rename the file through the API", "Scratch commit.", [new FileChange(one, null), new FileChange(two, "content")]),
        ];
    }

    private async Task<string> DefaultBranchTip(CancellationToken cancellationToken)
    {
        var parts = _repository.Split('/');
        var body = await Graphql(TipQuery, w =>
        {
            w.WriteString("o", parts[0]);
            w.WriteString("n", parts[1]);
        }, cancellationToken).ConfigureAwait(false);
        using (body)
        {
            return JsonText.FindString(body.RootElement, "data", "repository", "defaultBranchRef", "target", "oid")
                ?? throw new GitHubAppException("The repository has no default branch commit to start from.");
        }
    }

    private async Task<CommitFacts> ReadFacts(string oid, CancellationToken cancellationToken)
    {
        var parts = _repository.Split('/');
        using var body = await Graphql(FactsQuery, w =>
        {
            w.WriteString("o", parts[0]);
            w.WriteString("n", parts[1]);
            w.WriteString("id", oid);
        }, cancellationToken).ConfigureAwait(false);
        var commit = JsonText.Find(body.RootElement, "data", "repository", "object") is { ValueKind: JsonValueKind.Object } found
            ? found
            : throw new GitHubAppException($"GitHub did not return the published commit {oid}.");
        return new CommitFacts(
            oid,
            JsonText.FindString(commit, "signature", "state") ?? "NONE",
            JsonText.FindTrue(commit, "signature", "isValid"),
            JsonText.FindTrue(commit, "signature", "wasSignedByGitHub"),
            JsonText.FindString(commit, "signature", "signer", "login"),
            JsonText.FindString(commit, "author", "user", "login"),
            JsonText.FindString(commit, "committer", "name") ?? string.Empty,
            JsonText.FindString(commit, "committer", "email") ?? string.Empty,
            ListsTrailer(commit));
    }

    private static bool ListsTrailer(JsonElement commit) =>
        JsonText.Find(commit, "authors", "nodes") is { ValueKind: JsonValueKind.Array } nodes
        && nodes.EnumerateArray().Any(static node => JsonText.FindString(node, "email") == TrailerEmail);

    private async Task<JsonDocument> Graphql(string query, Action<Utf8JsonWriter> variables, CancellationToken cancellationToken)
    {
        var json = JsonText.Write(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("query", query);
            writer.WriteStartObject("variables");
            variables(writer);
            writer.WriteEndObject();
            writer.WriteEndObject();
        });
        var answer = await GitHubCall.Send(_client, "verification query", GitHubCall.Request(HttpMethod.Post, "graphql", HttpStatusCode.OK, json), _token, cancellationToken).ConfigureAwait(false);
        var document = JsonText.Parse(answer.Content);
        if (JsonText.GraphqlErrors(document.RootElement) is not { } errors)
        {
            return document;
        }

        document.Dispose();
        throw new GitHubAppException($"GitHub rejected the verification query {errors}.");
    }
}
