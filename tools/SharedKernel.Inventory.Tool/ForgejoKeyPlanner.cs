namespace SharedKernel.Inventory.Tool;

/// <summary>Compares the declared SSH keys with the keys that each existing account holds, without writing anything.</summary>
internal static class ForgejoKeyPlanner
{
    /// <summary>Reads the keys of every declared person who has an account; keys are compared by type and body, never by comment.</summary>
    /// <exception cref="HttpRequestException">Forgejo did not answer or refused a read.</exception>
    /// <exception cref="InvalidDataException">A response was not in the documented shape.</exception>
    public static async Task<ForgejoKeyPlan> Build(ForgejoApi api, IReadOnlyList<ForgejoPersonKeys> declared, IReadOnlySet<string> accounts, CancellationToken ct)
    {
        var add = new List<ForgejoKeyEntry>();
        var pending = new List<string>();
        var undeclared = new List<ForgejoKeyEntry>();
        foreach (var person in declared)
        {
            if (!accounts.Contains(person.Login))
            {
                pending.Add(person.Login);
                continue;
            }

            var listed = await api.List($"users/{Uri.EscapeDataString(person.Login)}/keys", ct).ConfigureAwait(false);
            var live = listed.Select(static key => ForgejoApi.Text(key, "key")).ToArray();
            var have = live.Select(ForgejoKeyMaterial.Blob).ToHashSet(StringComparer.Ordinal);
            var want = person.Keys.Select(ForgejoKeyMaterial.Blob).ToHashSet(StringComparer.Ordinal);
            add.AddRange(person.Keys.Where(key => !have.Contains(ForgejoKeyMaterial.Blob(key))).Select(key => new ForgejoKeyEntry(person.Login, key)));
            undeclared.AddRange(live.Where(key => !want.Contains(ForgejoKeyMaterial.Blob(key))).Select(key => new ForgejoKeyEntry(person.Login, key)));
        }

        return new(add, pending, undeclared);
    }
}
