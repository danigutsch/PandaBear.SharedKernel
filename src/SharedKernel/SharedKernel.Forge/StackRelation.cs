namespace SharedKernel.Forge;

/// <summary>Tells which open pull requests are stacked: their base is the head branch of another open pull request.</summary>
internal static class StackRelation
{
    /// <summary>
    /// Returns the base of each stacked head. A base that belongs to no open pull request is not a stack, because nothing is
    /// waiting to move it, and a pull request that targets its own head is left out, because holding it would wait for itself.
    /// </summary>
    /// <param name="pairs">The head and the base of every open pull request, the parked ones included.</param>
    public static Dictionary<string, string> Stacked(IEnumerable<(string Head, string Base)> pairs)
    {
        var rows = pairs.ToArray();
        var heads = rows.Select(static row => row.Head).ToHashSet(StringComparer.Ordinal);
        Dictionary<string, string> stacked = new(StringComparer.Ordinal);
        foreach (var (head, @base) in rows)
        {
            if (@base != head && heads.Contains(@base))
            {
                stacked[head] = @base;
            }
        }

        return stacked;
    }

    /// <summary>
    /// Returns the pull requests of the stack that ends at <paramref name="top"/>, bottom first, or the reason why there is none
    /// that can land as a whole: the chain does not start on <paramref name="trunk"/>, or a branch has two pull requests.
    /// </summary>
    public static (IReadOnlyList<QueuedPullRequest> Layers, string? Problem) Chain(IReadOnlyList<QueuedPullRequest> open, long top, string trunk)
    {
        var current = open.FirstOrDefault(pull => pull.Number == top);
        if (current is null)
        {
            return ([], $"#{top} is not an open pull request.");
        }

        List<QueuedPullRequest> layers = [current];
        while (current.Base != trunk)
        {
            var parents = open.Where(pull => pull.Head == current.Base).ToArray();
            if (parents.Length != 1 || layers.Contains(parents[0]))
            {
                return ([], parents.Length == 0
                    ? $"#{current.Number} targets {current.Base}, which is neither {trunk} nor the branch of an open pull request."
                    : $"The stack below #{current.Number} is not one chain: {current.Base} belongs to {parents.Length} open pull requests, or the chain is a loop.");
            }

            current = parents[0];
            layers.Add(current);
        }

        layers.Reverse();
        return (layers, null);
    }
}
