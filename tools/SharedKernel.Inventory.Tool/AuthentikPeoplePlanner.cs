namespace SharedKernel.Inventory.Tool;

/// <summary>Compares the declared people with the live users. Only declared usernames are managed; everything else is left alone.</summary>
internal static class AuthentikPeoplePlanner
{
    /// <summary>Builds the plan without reading or changing anything.</summary>
    internal static AuthentikPeoplePlan Build(AuthentikPeopleDeclaration declaration, IReadOnlyList<AuthentikAccount> live)
    {
        var byName = live.ToDictionary(static account => account.Username, StringComparer.Ordinal);
        var create = new List<AuthentikPerson>();
        var update = new List<AuthentikFieldChange>();
        var groups = new List<AuthentikGroupChange>();
        var password = new List<string>();
        foreach (var person in declaration.Members)
        {
            if (!byName.TryGetValue(person.Username, out var account))
            {
                create.Add(person);
                password.Add(person.Username);
                continue;
            }

            if (Differences(person, account) is { Count: > 0 } differences)
            {
                update.Add(new(person.Username, account.Pk, differences));
            }

            var add = person.Groups.Where(group => !account.Groups.Contains(group)).ToArray();
            var remove = account.Groups.Where(group => !person.Groups.Contains(group)).Order(StringComparer.Ordinal).ToArray();
            if (add.Length + remove.Length > 0)
            {
                groups.Add(new(person.Username, account.Pk, add, remove));
            }

            if (!account.HasPasswordDate)
            {
                password.Add(person.Username);
            }
        }

        var declared = declaration.Members.Select(static person => person.Username).ToHashSet(StringComparer.Ordinal);
        return new(create, update, groups, password, [.. live.Where(account => !declared.Contains(account.Username)).OrderBy(static account => account.Username, StringComparer.Ordinal)]);
    }

    private static List<AuthentikFieldDifference> Differences(AuthentikPerson person, AuthentikAccount account)
    {
        var differences = new List<AuthentikFieldDifference>();
        if (account.Name != person.DisplayName)
        {
            differences.Add(new("name", account.Name, person.DisplayName));
        }

        if (account.Email != person.Email)
        {
            differences.Add(new("email", account.Email, person.Email));
        }

        if (!account.IsActive)
        {
            differences.Add(new("is_active", "false", "true"));
        }

        return differences;
    }
}
