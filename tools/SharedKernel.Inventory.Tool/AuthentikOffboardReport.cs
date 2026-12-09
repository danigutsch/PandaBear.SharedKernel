namespace SharedKernel.Inventory.Tool;

/// <summary>Prints the ordered offboarding report: what this command does, what stays with the operator, and what is deliberately left.</summary>
internal static class AuthentikOffboardReport
{
    /// <summary>Prints the report. It is the same whether or not <paramref name="ack"/> is set, so the report and the revoke cannot disagree.</summary>
    internal static async Task Write(TextWriter output, AuthentikPeopleDeclaration declaration, AuthentikOffboardPlan plan, bool ack, CancellationToken ct)
    {
        var (username, account, declared, own) = plan;
        var lines = new List<string>
        {
            $"people offboard {(ack ? "apply" : "report")}: {username}",
            "Access only. Their calendars, files and photos are not reaped here.",
            "1. Remove them from the declaration   [operator]",
            declared ? "   STILL DECLARED: remove the entry first. Until it is gone, people apply enables the account again." : "   OK: the declaration no longer declares them.",
            "2. Disable the Authentik account and remove its groups   [--ack does this]",
        };
        lines.AddRange(account is null
            ? ["   no live Authentik user by that name (already gone, or never was)."]
            : [$"   user pk {account.Pk}, {account.Email}, {(account.IsActive ? "active" : "already disabled")}",
                $"   groups: {(account.Groups.Count == 0 ? "(none)" : string.Join(", ", account.Groups.Order(StringComparer.Ordinal)))}",
                "   Disabled, never deleted: the key is what every audit event naming them refers to.",
                .. own ? ["   REFUSED with --ack: this is the account of the API token in use."] : Array.Empty<string>()]);
        for (var step = 0; step < declaration.Offboarding.Count; step++)
        {
            lines.Add($"{step + 3}. {declaration.Offboarding[step]}   [operator]");
        }

        lines.AddRange(["LEFT, deliberately: this command reaps access and never data. Who decides what happens to what they made is the household, not this command. Ask before the accounts go, because afterwards nobody can ask them to export anything themselves."]);
        if (!ack)
        {
            lines.Add($"Nothing was changed. Step 2 runs with: people offboard --person {username} --ack");
        }

        foreach (var line in lines)
        {
            await output.WriteLineAsync(line.AsMemory(), ct).ConfigureAwait(false);
        }
    }
}
