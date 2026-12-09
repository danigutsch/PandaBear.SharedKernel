namespace SharedKernel.Inventory.Tool;

/// <summary>Prints a people plan. Output names accounts and fields, never a password, a link or a token.</summary>
internal static class AuthentikPeopleReport
{
    /// <summary>Prints one line per difference, a note per account that still needs a password or that nobody declared, and the summary.</summary>
    internal static async Task Write(TextWriter output, AuthentikPeoplePlan plan, IReadOnlyList<string> missingGroups, CancellationToken ct)
    {
        foreach (var group in missingGroups)
        {
            await Line(output, $"WARN group {group}: declared for a person but not present in Authentik (apply refuses until it exists)", ct).ConfigureAwait(false);
        }

        foreach (var person in plan.Create)
        {
            await Line(output, $"DRIFT {person.Username}: missing (would create)", ct).ConfigureAwait(false);
        }

        foreach (var change in plan.Update)
        {
            foreach (var difference in change.Differences.OrderBy(static difference => difference.Field, StringComparer.Ordinal))
            {
                await Line(output, $"DRIFT {change.Username}: {difference.Field} '{difference.Actual}' -> '{difference.Expected}'", ct).ConfigureAwait(false);
            }
        }

        foreach (var change in plan.Groups)
        {
            await Line(output, $"DRIFT {change.Username}: groups {string.Join(' ', change.Add.Select(static group => "+" + group).Concat(change.Remove.Select(static group => "-" + group)))}", ct).ConfigureAwait(false);
        }

        foreach (var username in plan.NeedsPassword)
        {
            await Line(output, $"NOTE {username}: no password set yet (apply sends or mints a set-password link)", ct).ConfigureAwait(false);
        }

        foreach (var account in plan.Undeclared)
        {
            await Line(output, $"NOTE {account.Username}: account is not declared{(account.IsSuperuser ? " (superuser)" : string.Empty)} (left alone)", ct).ConfigureAwait(false);
        }

        await Line(output, plan.Converged ? "OK live users and groups match the declaration" : "PENDING live users or groups differ from the declaration", ct).ConfigureAwait(false);
    }

    private static async Task Line(TextWriter output, string text, CancellationToken ct) => await output.WriteLineAsync(text.AsMemory(), ct).ConfigureAwait(false);
}
