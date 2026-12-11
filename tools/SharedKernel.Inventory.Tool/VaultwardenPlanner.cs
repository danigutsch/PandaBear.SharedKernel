namespace SharedKernel.Inventory.Tool;

/// <summary>Compares the declared items and their decrypted values with the items in the collection, by name. It reads nothing from the server and sends nothing.</summary>
internal static class VaultwardenPlanner
{
    /// <summary>Builds the plan.</summary>
    /// <param name="items">The declared items.</param>
    /// <param name="values">The decrypted value of each item, by item name.</param>
    /// <param name="live">The items that the collection holds.</param>
    /// <exception cref="InvalidDataException">Two live items in the collection share a declared name, so none can be chosen.</exception>
    internal static VaultwardenPlan Plan(IReadOnlyList<VaultwardenItem> items, IReadOnlyDictionary<string, string> values, IReadOnlyList<VaultwardenCipher> live)
    {
        var changes = new List<VaultwardenChange>();
        foreach (var item in items)
        {
            var matches = live.Where(cipher => cipher.Name == item.Name).ToList();
            if (matches.Count > 1)
            {
                throw new InvalidDataException($"{matches.Count} items in the collection are named '{item.Name}'; delete the extras in the web vault, then run again.");
            }

            changes.Add(matches.Count == 0 ? new VaultwardenChange(item, VaultwardenAction.Create, null, []) : Compare(item, values[item.Name], matches[0]));
        }

        var declared = items.Select(static item => item.Name).ToHashSet(StringComparer.Ordinal);
        var undeclared = live.Select(static cipher => cipher.Name).Where(name => !declared.Contains(name)).Order(StringComparer.Ordinal).ToList();
        live.Where(cipher => !changes.Any(change => ReferenceEquals(change.Live, cipher))).ToList().ForEach(static cipher => cipher.Wipe());
        return new VaultwardenPlan(changes, undeclared);
    }

    private static VaultwardenChange Compare(VaultwardenItem item, string value, VaultwardenCipher live)
    {
        if (live.Type != VaultwardenCipherWriter.TypeOf(item.Kind))
        {
            return new VaultwardenChange(item, VaultwardenAction.Replace, live, ["type"]);
        }

        var differing = new List<string>();
        if (!item.SeedOnly && !Matches(item, value, live))
        {
            differing.Add("value");
        }

        if (item.Kind == VaultwardenItemKind.Note && live.Fields.Any(field => field.Name == item.Field && field.Type != 1))
        {
            differing.Add("field visibility");
        }

        if (item.Kind == VaultwardenItemKind.Note && !live.Fields.Any(field => field.Name == item.Field))
        {
            differing.Add("field");
        }

        if (item.Kind == VaultwardenItemKind.Login && item.Username is not null && live.Username != item.Username)
        {
            differing.Add("username");
        }

        if (item.Kind == VaultwardenItemKind.Login && item.Uri is not null && !live.Uris.Contains(item.Uri, StringComparer.Ordinal))
        {
            differing.Add("address");
        }

        if (item.Notes is not null && live.Notes != item.Notes)
        {
            differing.Add("notes");
        }

        return new VaultwardenChange(item, differing.Count == 0 ? VaultwardenAction.Unchanged : VaultwardenAction.Update, live, differing);
    }

    private static bool Matches(VaultwardenItem item, string value, VaultwardenCipher live)
        => item.Kind == VaultwardenItemKind.Login
            ? live.Password == value
            : live.Fields.Any(field => field.Name == item.Field && field.Value == value);
}
