using System.Globalization;

namespace SharedKernel.Forge.Tests.Unit;

/// <summary>A forge in memory: its open pull requests, branches and checks, and a record of every call that changes it.</summary>
internal sealed class FakeForge : IPullRequestForge
{
    /// <summary>The commit of every pull request that is opened through <see cref="Open"/>.</summary>
    public const string CandidateSha = "candidate-sha";

    private readonly SortedDictionary<long, OpenPullRequest> _open = [];
    private readonly Dictionary<long, PullRequestOutcome> _done = [];
    private long _next = 100;

    /// <inheritdoc />
    public string Repository => "owner/name";

    /// <summary>Gets the branches of the repository.</summary>
    public Dictionary<string, ForgeBranch> Branches { get; } = new(StringComparer.Ordinal) { ["main"] = new ForgeBranch("trunk", []) };

    /// <summary>Gets the state of the one check of each commit; a commit that is not listed has no check.</summary>
    public Dictionary<string, string> States { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets how far each head is behind its base.</summary>
    public Dictionary<string, int> Behind { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets every call that changed the forge, in order.</summary>
    public List<string> Calls { get; } = [];

    /// <summary>Gets the commits whose checks were read.</summary>
    public List<string> ChecksRead { get; } = [];

    /// <summary>Gets or sets the state of the check of a pull request that is opened through <see cref="Open"/>.</summary>
    public string CandidateState { get; set; } = "success";

    /// <summary>Gets or sets what fails. It is asked with each call, such as <c>list</c> or a merge with its number, and what it returns is thrown.</summary>
    public Func<string, ForgeException?>? Fault { get; set; }

    /// <summary>Gets or sets a value indicating whether a head branch stays after a merge and after a delete.</summary>
    public bool KeepsBranches { get; set; }

    /// <summary>Adds an open pull request with one check in <paramref name="state"/>; its commit is <c>sha&lt;number&gt;</c>.</summary>
    public void Add(long number, string state = "success", int behind = 0, bool mergeable = true, string? head = null, string @base = "main", bool fromFork = false, bool draft = false, string? topic = null)
    {
        head ??= string.Create(CultureInfo.InvariantCulture, $"feat/{number}");
        var sha = string.Create(CultureInfo.InvariantCulture, $"sha{number}");
        _open[number] = new OpenPullRequest(number, string.Create(CultureInfo.InvariantCulture, $"feat: change {number}"), string.Empty, head, sha, @base, mergeable, fromFork, draft, topic);
        if (!fromFork && !head.StartsWith("refs/", StringComparison.Ordinal))
        {
            Branches[head] = new ForgeBranch(sha, []);
        }

        States[sha] = state;
        Behind[sha] = behind;
    }

    /// <summary>Moves an open pull request to another commit, which has the check of its old one.</summary>
    public void Rehead(long number, string sha)
    {
        var pull = _open[number];
        _open[number] = pull with { HeadSha = sha };
        States[sha] = States[pull.HeadSha];
    }

    /// <summary>Returns the calls that start with <paramref name="verb"/>.</summary>
    public string[] CallsOf(string verb) => [.. Calls.Where(call => call.StartsWith(verb + " ", StringComparison.Ordinal))];

    /// <inheritdoc />
    public Task<IReadOnlyList<OpenPullRequest>> ListOpen(CancellationToken cancellationToken)
    {
        Ask("list");
        return Task.FromResult<IReadOnlyList<OpenPullRequest>>([.. _open.Values]);
    }

    /// <inheritdoc />
    public Task<PullRequestOutcome> Read(long number, CancellationToken cancellationToken)
    {
        Ask(string.Create(CultureInfo.InvariantCulture, $"read #{number}"));
        return Task.FromResult(_open.TryGetValue(number, out var pull) ? new PullRequestOutcome(true, false, pull.HeadSha) : _done[number]);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<CommitCheck>> ReadChecks(string sha, CancellationToken cancellationToken)
    {
        ChecksRead.Add(sha);
        return Task.FromResult<IReadOnlyList<CommitCheck>>(States.TryGetValue(sha, out var state) ? [new CommitCheck("check", state, null)] : []);
    }

    /// <inheritdoc />
    public Task<ForgeBranch?> FindBranch(string name, CancellationToken cancellationToken)
    {
        Ask($"find {name}");
        return Task.FromResult(Branches.GetValueOrDefault(name));
    }

    /// <inheritdoc />
    public Task<int> CountBehind(string headSha, string baseSha, CancellationToken cancellationToken) => Task.FromResult(Behind.GetValueOrDefault(headSha));

    /// <inheritdoc />
    public Task<IReadOnlyList<ActionTask>> ListTasks(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ActionTask>>([]);

    /// <inheritdoc />
    public Task Merge(long number, MergeRequest request, CancellationToken cancellationToken)
    {
        Ask(string.Create(CultureInfo.InvariantCulture, $"merge #{number}"));
        Calls.Add(string.Create(CultureInfo.InvariantCulture, $"merge #{number} {request.HeadSha} {request.Style}"));
        var pull = _open[number];
        _open.Remove(number);
        _done[number] = new PullRequestOutcome(false, true, pull.HeadSha);
        if (request.DeleteBranch && !KeepsBranches)
        {
            Branches.Remove(pull.Head);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<long> Open(NewPullRequest pullRequest, CancellationToken cancellationToken)
    {
        Ask("open");
        var number = _next++;
        Calls.Add($"open {pullRequest.Head} onto {pullRequest.Base}");
        _open[number] = new OpenPullRequest(number, pullRequest.Title, pullRequest.Body, pullRequest.Head, CandidateSha, pullRequest.Base, true, false, false, null);
        Branches[pullRequest.Head] = new ForgeBranch(CandidateSha, []);
        States[CandidateSha] = CandidateState;
        return Task.FromResult(number);
    }

    /// <inheritdoc />
    public Task Close(long number, CancellationToken cancellationToken)
    {
        Ask(string.Create(CultureInfo.InvariantCulture, $"close #{number}"));
        Calls.Add(string.Create(CultureInfo.InvariantCulture, $"close #{number}"));
        if (_open.Remove(number, out var pull))
        {
            _done[number] = new PullRequestOutcome(false, false, pull.HeadSha);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task Comment(long number, string body, CancellationToken cancellationToken)
    {
        Ask(string.Create(CultureInfo.InvariantCulture, $"comment #{number}"));
        Calls.Add(string.Create(CultureInfo.InvariantCulture, $"comment #{number}"));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task DeleteBranch(string name, CancellationToken cancellationToken)
    {
        Ask($"delete {name}");
        Calls.Add($"delete {name}");
        if (!KeepsBranches)
        {
            Branches.Remove(name);
        }

        return Task.CompletedTask;
    }

    private void Ask(string call)
    {
        if (Fault?.Invoke(call) is { } fault)
        {
            throw fault;
        }
    }
}
