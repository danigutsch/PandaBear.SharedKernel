using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the declared ordinary accounts.</summary>
internal static class JellyfinRosterReader
{
    /// <exception cref="FormatException">The roster is incomplete, repeats a name or holds an unsupported value.</exception>
    internal static JellyfinRoster Read(YamlValue node)
    {
        var fields = Fields(node, "lockout", "disableUnlisted", "accounts");
        var lockout = Count(fields["lockout"], 20);
        var accounts = Items(fields["accounts"]).Select(ReadAccount).ToArray();
        if (lockout == 0 || accounts.Select(static account => account.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != accounts.Length)
        {
            throw JellyfinSiteReader.Invalid("users needs a lockout from 1 to 20 and each account name once.");
        }

        return new(lockout, Flag(fields["disableUnlisted"]), accounts);
    }

    private static JellyfinAccount ReadAccount(YamlValue node)
    {
        var fields = Fields(node, "name", "passwordRef");
        return new(JellyfinSiteReader.UserName(fields["name"]), JellyfinSiteReader.Reference(fields["passwordRef"]));
    }
}
