using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>A declared service account and the environment variable that holds its API token.</summary>
/// <param name="Account">The username the token must belong to.</param>
/// <param name="TokenReference">The environment variable that holds the token, never the token itself.</param>
internal sealed record AccountCredential(string Account, string TokenReference)
{
    /// <summary>Reads a credential from the declaration node, validating the account name and the token reference.</summary>
    internal static AccountCredential Read(YamlValue node)
    {
        var fields = SiteDeclarationFields.Fields(node, "account", "tokenRef");
        return From(SiteDeclarationFields.Text(fields["account"]), SiteDeclarationFields.Text(fields["tokenRef"]));
    }

    /// <summary>Validates and builds a credential.</summary>
    /// <exception cref="FormatException">The account name contains whitespace, or the reference holds more than a variable name.</exception>
    internal static AccountCredential From(string account, string reference)
    {
        if (account.Any(char.IsWhiteSpace))
        {
            throw new FormatException("account must name the username the token belongs to.");
        }

        if (reference.Contains('=', StringComparison.Ordinal) || reference.Any(char.IsWhiteSpace))
        {
            throw new FormatException("tokenRef must name an environment variable, not hold a token.");
        }

        return new(account, reference);
    }
}
