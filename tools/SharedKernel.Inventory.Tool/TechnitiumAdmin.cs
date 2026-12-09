using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;
using static SharedKernel.Inventory.Tool.TechnitiumSiteFile;

namespace SharedKernel.Inventory.Tool;

/// <summary>The administration origin and the credential reference of one Technitium site.</summary>
/// <param name="Origin">Administration API origin without a path.</param>
/// <param name="User">Administrator user name.</param>
/// <param name="PasswordRef">Name of the environment variable that holds the administrator password.</param>
internal sealed record TechnitiumAdmin(Uri Origin, string User, string PasswordRef)
{
    /// <summary>Reads the endpoint and administrator reference without resolving the credential.</summary>
    /// <exception cref="FormatException">The origin or reference is unusable.</exception>
    internal static TechnitiumAdmin Read(YamlValue endpoint, YamlValue admin)
    {
        var fields = Fields(admin, "username", "passwordRef");
        var user = Text(fields["username"]);
        return DnsRecordOperator.Origin(Text(endpoint)) is { } origin && user == user.Trim() && user.Length <= 255
            ? new(origin, user, Reference(fields["passwordRef"]))
            : throw Invalid();
    }
}
