using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Compares the declared ordinary accounts with the server's, proving each credential by signing in with it.</summary>
internal sealed class JellyfinUserPlanner(JellyfinApi api, JellyfinRoster roster, string administrator, IReadOnlyDictionary<string, string> secrets)
{
    /// <summary>Returns one change per account that is missing, wrong or not declared.</summary>
    /// <param name="session">The administrator session.</param>
    /// <param name="ct">Cancels the reads.</param>
    public async Task<IEnumerable<JellyfinChange>> Plan(JellyfinSession session, CancellationToken ct)
    {
        var users = await api.List("Users", session, ct).ConfigureAwait(false);
        var live = users.ToLookup(static user => (string?)user["Name"] ?? string.Empty, StringComparer.OrdinalIgnoreCase);
        var changes = new List<JellyfinChange>();
        foreach (var account in roster.Accounts)
        {
            var user = live[account.Name].FirstOrDefault();
            if (user is null)
            {
                changes.Add(new([$"user {account.Name}: missing, declared"], async token => await Create(account, session, token).ConfigureAwait(false)));
            }
            else if (await Account(account, user, session, ct).ConfigureAwait(false) is { } change)
            {
                changes.Add(change);
            }
        }

        if (roster.DisableUnlisted)
        {
            changes.AddRange(live.SelectMany(static group => group).Where(Unlisted).Select(user => Disable(user, session)));
        }

        return changes;

        bool Unlisted(JsonObject user)
            => (string?)user["Name"] is { } name && !string.Equals(name, administrator, StringComparison.OrdinalIgnoreCase) && !user["Policy"].IsTrue("IsDisabled")
                && !roster.Accounts.Any(account => string.Equals(account.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<JellyfinChange?> Account(JellyfinAccount account, JsonObject user, JellyfinSession session, CancellationToken ct)
    {
        var lines = new List<string>();
        var id = (string?)user["Id"] ?? throw new InvalidDataException("A user has no id.");
        var reset = await api.SignIn(account.Name, secrets[account.PasswordRef], ct).ConfigureAwait(false) is null;
        if (reset)
        {
            lines.Add($"user {account.Name}: the declared password does not authenticate");
        }

        var policy = user["Policy"] as JsonObject ?? [];
        lines.AddRange(Drift(account.Name, policy));
        return lines.Count == 0 ? null : new(lines, async token =>
        {
            if (reset)
            {
                await api.Send(HttpMethod.Post, $"Users/{id}/Password", session, new JsonObject { ["NewPw"] = secrets[account.PasswordRef] }, token).ConfigureAwait(false);
            }

            await Converge(id, policy, session, token).ConfigureAwait(false);
        });
    }

    // An ordinary account is never a server administrator, is enabled, and locks out after the declared failed sign-ins. The administrator is never judged:
    // with no second administrator a locked administrator ends the tool.
    private IEnumerable<string> Drift(string name, JsonObject policy)
    {
        if (policy.IsTrue("IsDisabled"))
        {
            yield return $"user {name}: disabled, declared";
        }

        if (policy.IsTrue("IsAdministrator"))
        {
            yield return $"user {name}: has server administrator rights";
        }

        if (!JsonNode.DeepEquals(policy["LoginAttemptsBeforeLockout"], JsonValue.Create(roster.Lockout)))
        {
            yield return $"user {name}: locks out after {policy["LoginAttemptsBeforeLockout"]?.ToJsonString() ?? "absent"} failed sign-ins, declared {roster.Lockout}";
        }
    }

    private async Task Create(JellyfinAccount account, JellyfinSession session, CancellationToken ct)
    {
        await api.Send(HttpMethod.Post, "Users/New", session, new JsonObject { ["Name"] = account.Name, ["Password"] = secrets[account.PasswordRef] }, ct).ConfigureAwait(false);
        var users = await api.List("Users", session, ct).ConfigureAwait(false);
        var created = users.FirstOrDefault(user => string.Equals((string?)user["Name"], account.Name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("The server did not list the account it created.");
        await Converge((string?)created["Id"] ?? throw new InvalidDataException("A user has no id."), created["Policy"] as JsonObject ?? [], session, ct).ConfigureAwait(false);
    }

    // The policy endpoint replaces the whole policy, so every member that is not managed is carried over.
    private async Task Converge(string id, JsonObject policy, JellyfinSession session, CancellationToken ct)
    {
        var merged = (JsonObject)policy.DeepClone();
        merged["IsAdministrator"] = false;
        merged["IsDisabled"] = false;
        merged["LoginAttemptsBeforeLockout"] = roster.Lockout;
        await api.Send(HttpMethod.Post, $"Users/{id}/Policy", session, merged, ct).ConfigureAwait(false);
    }

    // Disabled, never deleted: the step is reversible and the person's watch history stays.
    private JellyfinChange Disable(JsonObject user, JellyfinSession session)
    {
        var policy = (JsonObject)(user["Policy"] as JsonObject ?? []).DeepClone();
        policy["IsDisabled"] = true;
        return new([$"user {(string?)user["Name"]}: enabled but not declared, to be disabled"], async ct => await api.Send(HttpMethod.Post, $"Users/{(string?)user["Id"]}/Policy", session, policy, ct).ConfigureAwait(false));
    }
}
