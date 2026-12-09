namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the Apple configuration profile of one person: a calendar and a contacts account, with no password and no principal URL, so that the device asks for the password at install time.</summary>
internal static class DavProfileRenderer
{
    /// <summary>Renders the profile.</summary>
    /// <param name="declaration">The declared profile wording and namespace.</param>
    /// <param name="person">The person; the profile is built for nobody else.</param>
    /// <param name="domain">The public domain.</param>
    /// <returns>The bytes of the property list.</returns>
    /// <exception cref="ArgumentException">A value holds a character that XML cannot carry.</exception>
    internal static byte[] Render(DavProfileDeclaration declaration, AuthentikPerson person, string domain)
    {
        var identifier = $"{declaration.Namespace}.{person.Username}";
        return PlistWriter.Write(new(StringComparer.Ordinal)
        {
            ["PayloadType"] = "Configuration",
            ["PayloadVersion"] = 1,
            ["PayloadIdentifier"] = identifier,
            ["PayloadUUID"] = NameBasedUuid.Create(identifier),
            ["PayloadDisplayName"] = $"{declaration.Organization} calendars & contacts ({person.DisplayName})",
            ["PayloadDescription"] = $"{declaration.Description} The password is prompted for at install time.",
            ["PayloadOrganization"] = declaration.Organization,
            ["PayloadRemovalDisallowed"] = false,
            ["PayloadContent"] = new List<object> { Account("caldav", "CalDAV", declaration, person, domain), Account("carddav", "CardDAV", declaration, person, domain) }
        });
    }

    private static SortedDictionary<string, object> Account(string kind, string prefix, DavProfileDeclaration declaration, AuthentikPerson person, string domain)
    {
        var identifier = $"{declaration.Namespace}.{kind}.{person.Username}";
        return new(StringComparer.Ordinal)
        {
            ["PayloadType"] = $"com.apple.{kind}.account",
            ["PayloadVersion"] = 1,
            ["PayloadIdentifier"] = identifier,
            ["PayloadUUID"] = NameBasedUuid.Create(identifier),
            ["PayloadDisplayName"] = $"{prefix} ({domain})",
            [$"{prefix}AccountDescription"] = $"{declaration.Organization} {prefix} — {person.DisplayName}",
            [$"{prefix}HostName"] = $"{declaration.HostLabel}.{domain}",
            [$"{prefix}Port"] = 443,
            [$"{prefix}UseSSL"] = true,
            [$"{prefix}Username"] = person.Username
        };
    }
}
