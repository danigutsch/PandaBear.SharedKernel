using static SharedKernel.Inventory.Tool.OpenCloudSiteFile;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>A private, versioned declaration of one OpenCloud instance's app-token service and the operator that manages it.</summary>
/// <param name="Server">The instance origin; HTTPS, or plain HTTP only for a loopback address.</param>
/// <param name="AdminUser">The administrator account the operator authenticates as.</param>
/// <param name="AdminTokenRef">The environment variable that holds the administrator's app token; the declaration never holds it.</param>
/// <param name="Roster">The accounts a token may be minted for.</param>
/// <param name="Expiry">How long a minted token lasts, as minutes or hours.</param>
/// <param name="Switch">The commands that turn impersonation on and off.</param>
internal sealed record OpenCloudTokenSite(Uri Server, string AdminUser, string AdminTokenRef, IReadOnlyList<string> Roster, string Expiry, OpenCloudSwitch Switch)
{
    /// <summary>The expiry that applies when the declaration names none: a year, so a household is not re-enrolled every few months.</summary>
    internal const string DefaultExpiry = "8760h";

    /// <summary>Reads and validates the whole declaration before any credential is read or any request or command is made.</summary>
    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous, unsafe or contains an unknown value.</exception>
    internal static async Task<OpenCloudTokenSite> Read(string path, CancellationToken ct)
    {
        var root = await OpenCloudSiteFile.Read(path, ["server", "admin", "roster", "impersonation"], ["expiry"], ct).ConfigureAwait(false);
        var admin = Fields(root["admin"], "username", "tokenRef");
        var roster = Items(root["roster"]).Select(static item => Scalar(item, OpenCloudNames.IsUser)).ToArray();
        if (roster.Length is 0 or > 256 || roster.Distinct(StringComparer.Ordinal).Count() != roster.Length)
        {
            throw Invalid();
        }

        return new(OpenCloudNames.Origin(Text(root["server"])) ?? throw Invalid(), Scalar(admin["username"], OpenCloudNames.IsUser), Scalar(admin["tokenRef"], OpenCloudNames.IsReference),
            roster, root.TryGetValue("expiry", out var expiry) ? Scalar(expiry, static text => OpenCloudNames.IsExpiry(text)) : DefaultExpiry, OpenCloudSwitch.Read(root["impersonation"]));
    }
}
