namespace SharedKernel.Inventory.Tool;

/// <summary>Writes one line per finding. A line names items and attributes, never a value, a key or a token.</summary>
internal static class VaultwardenReport
{
    /// <summary>Writes the lines of a plan and returns whether any item needs work.</summary>
    /// <param name="output">The destination.</param>
    /// <param name="plan">The plan.</param>
    internal static async Task<bool> Write(TextWriter output, VaultwardenPlan plan)
    {
        foreach (var change in plan.Changes)
        {
            await output.WriteLineAsync(Line(change)).ConfigureAwait(false);
        }

        foreach (var name in plan.Undeclared)
        {
            await output.WriteLineAsync($"NOTE undeclared item '{name}' is in the collection and left alone").ConfigureAwait(false);
        }

        return !plan.IsEmpty;
    }

    private static string Line(VaultwardenChange change)
        => change.Action switch
        {
            VaultwardenAction.Unchanged => $"OK item '{change.Item.Name}'",
            VaultwardenAction.Create => $"PENDING item '{change.Item.Name}': create",
            VaultwardenAction.Replace => $"PENDING item '{change.Item.Name}': replace, because its type differs; the old item moves to the trash",
            _ => $"PENDING item '{change.Item.Name}': update {string.Join(", ", change.Attributes)}"
        };
}
