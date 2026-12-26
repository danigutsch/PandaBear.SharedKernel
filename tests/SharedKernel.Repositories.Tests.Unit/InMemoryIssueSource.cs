namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Keeps one pull request and its issues in memory in place of a forge.</summary>
/// <param name="pullRequest">The pull request that every read returns.</param>
internal sealed class InMemoryIssueSource(PullRequestDescription pullRequest) : IPullRequestIssueSource
{
    /// <summary>The head commit of the pull request that <see cref="WithBody"/> creates.</summary>
    public const string Head = "0123456789abcdef0123456789abcdef01234567";

    /// <summary>Gets the issues of <see cref="Repository"/> by number.</summary>
    public Dictionary<long, ReferencedIssue> Issues { get; } = [];

    /// <summary>Gets or sets what reading the pull request does first, such as failing or waiting.</summary>
    public Func<CancellationToken, Task> BeforePullRequest { get; set; } = static _ => Task.CompletedTask;

    /// <summary>Creates a source whose pull request is open, at <see cref="Head"/> on the branch <c>topic</c>, and has a description.</summary>
    /// <param name="body">The description.</param>
    public static InMemoryIssueSource WithBody(string body) => new(new PullRequestDescription(2, IsOpen: true, Head, "topic", "Title", body));

    /// <inheritdoc />
    public string Repository => "owner/name";

    /// <inheritdoc />
    public async Task<PullRequestDescription> ReadPullRequest(long number, CancellationToken cancellationToken)
    {
        await BeforePullRequest(cancellationToken);
        return pullRequest;
    }

    /// <inheritdoc />
    public Task<ReferencedIssue?> ReadIssue(string repository, long number, CancellationToken cancellationToken) =>
        Task.FromResult(repository == Repository ? Issues.GetValueOrDefault(number) : null);
}
