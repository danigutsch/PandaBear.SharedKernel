using SharedKernel.InputNormalization;

namespace SharedKernel.CI;

/// <summary>
/// Decides whether the tree of a pushed commit already passed a check on one of its parents, as after the merge of a pull
/// request that contained the tip of its base. It fails open: whatever cannot be proven runs the job.
/// </summary>
public static class GreenTreeFinder
{
    private const string Success = "success";

    /// <summary>
    /// Compares the tree of <see cref="GreenTreeRequest.Commit"/> with those of its parents in the local checkout, in parent
    /// order, and reads the statuses of the first parent that has the same tree. The job can be skipped when at least one
    /// status matches the context and every status that matches it is <c>success</c>.
    /// </summary>
    /// <param name="request">The pushed commit and the check.</param>
    /// <param name="machine">Runs Git.</param>
    /// <param name="readStatuses">Reads the latest status of each context of a commit, such as <c>ForgejoCommitStatuses.Read</c> of the Forgejo provider.</param>
    /// <param name="ct">Cancels the search.</param>
    /// <returns>The decision. A Git run or a status request that fails is a decision to run the job, with the failure as its reason.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/>, <paramref name="machine"/>, or <paramref name="readStatuses"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    public static async Task<GreenTreeDecision> Find(
        GreenTreeRequest request, CiMachine machine, Func<string, CancellationToken, Task<IReadOnlyList<CommitStatus>>> readStatuses, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(readStatuses);

        GreenTreeDecision decision;
        try
        {
            decision = await Decide(request, machine, readStatuses, ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested && exception is HttpRequestException
            or InvalidDataException
            or InvalidOperationException
            or IOException
            or TimeoutException)
        {
            // WHY: The message of a failed Git run has a line for each stream, and a reason is one line.
            var lines = exception.Message.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            decision = Run("the tree is not proven green: " + string.Join(' ', lines));
        }

        return decision with { Reason = ControlCharacters.Escape(decision.Reason) };
    }

    private static async Task<GreenTreeDecision> Decide(
        GreenTreeRequest request, CiMachine machine, Func<string, CancellationToken, Task<IReadOnlyList<CommitStatus>>> readStatuses, CancellationToken ct)
    {
        if (request.EventName != "push")
        {
            return Run($"the event is '{request.EventName}', and only a push can repeat a tree that passed.");
        }

        var commitAndParents = await Git(machine, request.Root, ["rev-list", "--parents", "--max-count=1", "HEAD"], ct).ConfigureAwait(false);
        var commits = commitAndParents.Split(' ');
        if (commits[0] != request.Commit)
        {
            return Run($"the checkout is at {commits[0]}, not at {request.Commit}.");
        }

        if (commits.Length == 1)
        {
            // WHY: Git lists no parent for a commit at the boundary of a shallow clone, as for a root commit.
            return Run($"the checkout holds no parent of {request.Commit}; a shallow checkout needs a depth of at least 2.");
        }

        var tree = await Tree(machine, request.Root, request.Commit, ct).ConfigureAwait(false);
        foreach (var parent in commits.Skip(1))
        {
            if (await Tree(machine, request.Root, parent, ct).ConfigureAwait(false) == tree)
            {
                return Judge(request, parent, await readStatuses(parent, ct).ConfigureAwait(false));
            }
        }

        return Run($"no parent of {request.Commit} has its tree.");
    }

    private static GreenTreeDecision Judge(GreenTreeRequest request, string parent, IReadOnlyList<CommitStatus> statuses)
    {
        CommitStatus[] matching = [.. statuses.Where(status => request.ContextIsPrefix
            ? status.Context.StartsWith(request.Context, StringComparison.Ordinal)
            : status.Context == request.Context)];
        if (matching.Length == 0)
        {
            var wanted = request.ContextIsPrefix ? $"a context that starts with '{request.Context}'" : $"the context '{request.Context}'";
            return Run($"parent {parent} has the same tree, but no status of {wanted}.");
        }

        return matching.FirstOrDefault(static status => status.State != Success) is { } other
            ? Run($"parent {parent} has the same tree, but '{other.Context}' is '{other.State}' there.")
            : new GreenTreeDecision(true, $"parent {parent} has the tree of {request.Commit}, and '{matching[0].Context}' succeeded there.");
    }

    private static GreenTreeDecision Run(string reason) => new(false, reason);

    // WHY: The commit API of Forgejo returns the ID of the commit as the ID of its tree, so only Git can compare trees.
    private static async Task<string> Tree(CiMachine machine, string root, string commit, CancellationToken ct) =>
        await Git(machine, root, ["rev-parse", "--verify", commit + "^{tree}"], ct).ConfigureAwait(false);

    private static async Task<string> Git(CiMachine machine, string root, string[] arguments, CancellationToken ct)
    {
        var output = await machine.RunGit(arguments, root, ct).ConfigureAwait(false);
        return output.Trim();
    }
}
