namespace SharedKernel.Inventory.Tool;

/// <summary>Selects the one person that a profile is built for. A profile can only ever be built for someone who is declared.</summary>
internal static class GeneratorPeople
{
    /// <summary>Finds a person who belongs to <paramref name="group"/>.</summary>
    /// <param name="people">The declared roster, or <see langword="null"/>.</param>
    /// <param name="group">The group that a person must belong to.</param>
    /// <param name="username">The requested user name.</param>
    /// <exception cref="FormatException">There is no roster, or the user is not a member of the group; the message lists the members.</exception>
    internal static AuthentikPerson Named(AuthentikPeopleDeclaration? people, string group, string username)
    {
        var members = (people ?? throw new FormatException("The declaration has no people section.")).Members.Where(person => person.Groups.Contains(group, StringComparer.Ordinal)).ToArray();
        return members.FirstOrDefault(person => person.Username == username)
            ?? throw new FormatException($"'{username}' is not a member of {group}; the roster has: [{string.Join(", ", members.Select(static person => person.Username).Order(StringComparer.Ordinal))}]");
    }
}
