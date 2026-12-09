namespace SharedKernel.Inventory.Tool;

/// <summary>What a read of the instance found against the declared branch protection.</summary>
internal sealed class ForgejoProtectionPlan
{
    /// <summary>Gets the reasons an apply is refused: unsafe or unverifiable state that writing a rule would only entrench.</summary>
    internal List<string> Problems { get; } = [];

    /// <summary>Gets the declared rules that do not exist yet.</summary>
    internal List<ForgejoRule> Creates { get; } = [];

    /// <summary>Gets the live rules that differ from the declaration.</summary>
    internal List<ForgejoChange> Updates { get; } = [];

    /// <summary>Gets the repositories whose merged-branch deletion setting differs from the declaration.</summary>
    internal List<ForgejoChange> Settings { get; } = [];

    /// <summary>Gets the declared repositories whose rule and setting match, as positive evidence.</summary>
    internal List<string> Matching { get; } = [];

    /// <summary>Gets the live rules that the declaration does not mention. They are reported and never deleted.</summary>
    internal List<string> Undeclared { get; } = [];

    /// <summary>Gets a value indicating whether nothing is refused and nothing differs.</summary>
    internal bool Converged => Problems.Count == 0 && Creates.Count == 0 && Updates.Count == 0 && Settings.Count == 0;

    /// <summary>Writes one line per finding.</summary>
    internal async Task Report(TextWriter output, CancellationToken ct)
    {
        foreach (var problem in Problems)
        {
            await output.WriteLineAsync($"REFUSED {problem}".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var rule in Creates)
        {
            await output.WriteLineAsync($"DRIFT {rule.Repository}: no rule for branch '{rule.Branch}' (would create)".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var change in Updates.Concat(Settings))
        {
            await output.WriteLineAsync($"DRIFT {change.Rule.Repository}: {(change.RuleName is null ? "repository setting" : $"rule '{change.RuleName}'")} differs: {string.Join("; ", change.Differences)}".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var note in Undeclared)
        {
            await output.WriteLineAsync($"NOTE {note} (left alone: removal is a human decision)".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var repository in Matching)
        {
            await output.WriteLineAsync($"OK {repository}: rule and setting match".AsMemory(), ct).ConfigureAwait(false);
        }
    }
}
