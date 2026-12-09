using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>The break-glass administrator of an Immich instance and the accounts that are to hold the administrator role.</summary>
/// <param name="Email">The administrator's address, compared without regard to case because Immich normalizes account addresses.</param>
/// <param name="Name">The administrator's display name.</param>
/// <param name="PasswordRef">The name of the environment variable that holds the administrator's password.</param>
/// <param name="Admins">Addresses of accounts that must be administrators once they exist.</param>
internal sealed record ImmichAdminDeclaration(string Email, string Name, string PasswordRef, IReadOnlyList<string> Admins)
{
    /// <summary>Reads the <c>admin</c> section.</summary>
    /// <exception cref="FormatException">The section is incomplete, ambiguous or unsafe.</exception>
    internal static ImmichAdminDeclaration Read(YamlValue node)
    {
        var fields = Fields(node, ["email", "name", "passwordRef"], ["admins"]);
        var email = Address(fields["email"]);
        var admins = fields.TryGetValue("admins", out var list) ? Items(list).Select(Address).ToArray() : [];
        if (admins.Distinct(StringComparer.OrdinalIgnoreCase).Count() != admins.Length)
        {
            throw new FormatException("admin.admins lists an address twice.");
        }

        // A person's own address would make that person's single sign-on login link to the break-glass account.
        if (admins.Contains(email, StringComparer.OrdinalIgnoreCase))
        {
            throw new FormatException("admin.email is the break-glass identity and must not also be a person listed in admin.admins.");
        }

        var name = Text(fields["name"]);
        return name.Length > 100 || name != name.Trim() ? throw new FormatException("admin.name is invalid.") : new(email, name, ImmichSite.Reference(fields["passwordRef"]), admins);
    }

    private static string Address(YamlValue value)
        => Text(value) is { Length: <= 254 } text && text == text.Trim() && text.Count(static c => c == '@') == 1 && !text.StartsWith('@', StringComparison.Ordinal) && !text.EndsWith('@', StringComparison.Ordinal) && !text.Any(char.IsWhiteSpace)
            ? text : throw new FormatException("An address is invalid.");
}
