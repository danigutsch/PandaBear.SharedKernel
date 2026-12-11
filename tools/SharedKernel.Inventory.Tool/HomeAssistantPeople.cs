using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the declared people of a site and rejects ambiguous accounts and credential references.</summary>
internal static class HomeAssistantPeople
{
    private const int MaximumPeople = 50;
    private const int MaximumLength = 255;

    /// <summary>Reads every person and requires logins and credential references that cannot collide with each other or with the declared owner, administrator and reader.</summary>
    /// <exception cref="FormatException">The sequence is empty, oversized, duplicated or contains an unusable account or reference.</exception>
    internal static IReadOnlyList<HomeAssistantPerson> Read(YamlValue value, IReadOnlyCollection<HomeAssistantLogin> accounts)
    {
        var items = Items(value);
        if (items.Count is 0 or > MaximumPeople)
        {
            throw Invalid();
        }

        var people = new List<HomeAssistantPerson>();
        var logins = new HashSet<string>(accounts.Select(static account => account.Username), StringComparer.Ordinal);
        var references = new HashSet<string>(accounts.Select(static account => account.PasswordRef), StringComparer.Ordinal);
        foreach (var item in items)
        {
            var fields = Fields(item, "username", "name", "passwordRef");
            var person = new HomeAssistantPerson(Text(fields["username"]), Text(fields["name"]), Text(fields["passwordRef"]));
            if (!Usable(person) || !logins.Add(person.Username) || !references.Add(person.PasswordRef))
            {
                throw Invalid();
            }

            people.Add(person);
        }

        return people;
    }

    private static bool Usable(HomeAssistantPerson person)
        => person.Username.Length <= MaximumLength && person.Name.Length <= MaximumLength && !person.Username.Any(static c => char.IsUpper(c) || char.IsWhiteSpace(c))
            && !person.PasswordRef.Contains('=', StringComparison.Ordinal) && person.Name == person.Name.Trim();

    private static FormatException Invalid() => new("Invalid Home Assistant people declaration.");
}
