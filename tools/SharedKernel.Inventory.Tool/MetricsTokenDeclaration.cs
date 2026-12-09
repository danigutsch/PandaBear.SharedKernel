using static SharedKernel.Inventory.Tool.SiteDeclarationFields;
using static SharedKernel.Inventory.Tool.TechnitiumSiteFile;

namespace SharedKernel.Inventory.Tool;

/// <summary>The dedicated view-only user and the token name of one site's metrics scrape.</summary>
/// <param name="Admin">Administration origin and credential reference.</param>
/// <param name="User">Dedicated user that owns the token.</param>
/// <param name="TokenName">Name shown for the token in the administration console.</param>
internal sealed record MetricsTokenDeclaration(TechnitiumAdmin Admin, string User, string TokenName)
{
    /// <summary>Reads and validates the declaration before any credential is resolved.</summary>
    /// <exception cref="FormatException">A field is missing, unknown or malformed, or the user could be an administrator.</exception>
    internal static async Task<MetricsTokenDeclaration> Read(string path, CancellationToken ct)
    {
        var root = await TechnitiumSiteFile.Read(path, ct, "version", "endpoint", "admin", "metrics").ConfigureAwait(false);
        var metrics = Fields(root["metrics"], "user", "tokenName");
        var admin = TechnitiumAdmin.Read(root["endpoint"], root["admin"]);
        var user = Text(metrics["user"]);
        var name = Text(metrics["tokenName"]);

        // A token carries the full rights of its user, so the scrape user must never be the administrator.
        return user.Length <= 64 && user.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '_' or '-')
            && !user.Equals(admin.User, StringComparison.OrdinalIgnoreCase) && !user.Equals("admin", StringComparison.Ordinal) && name == name.Trim() && name.Length <= 64
            ? new(admin, user, name)
            : throw Invalid();
    }
}
