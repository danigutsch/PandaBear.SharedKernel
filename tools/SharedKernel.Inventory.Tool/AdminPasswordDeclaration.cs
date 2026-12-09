using static SharedKernel.Inventory.Tool.SiteDeclarationFields;
using static SharedKernel.Inventory.Tool.TechnitiumSiteFile;

namespace SharedKernel.Inventory.Tool;

/// <summary>The environment references of the desired and the replaced administrator password of one site.</summary>
/// <param name="Admin">Administration origin, user and the reference of the desired password.</param>
/// <param name="Previous">References of the values the live password may still be, tried in order and never more than two.</param>
internal sealed record AdminPasswordDeclaration(TechnitiumAdmin Admin, IReadOnlyList<string> Previous)
{
    /// <summary>Reads and validates the declaration before any credential is resolved.</summary>
    /// <exception cref="FormatException">A field is missing, unknown or malformed, or a reference is repeated.</exception>
    internal static async Task<AdminPasswordDeclaration> Read(string path, CancellationToken ct)
    {
        var root = await TechnitiumSiteFile.Read(path, ct, "version", "endpoint", "admin", "previous").ConfigureAwait(false);
        var admin = TechnitiumAdmin.Read(root["endpoint"], root["admin"]);
        var previous = Items(root["previous"]).Select(Reference).ToList();

        // Technitium locks an account after repeated failures, so the number of values that may be tried is bounded.
        return previous.Count is 1 or 2 && previous.Append(admin.PasswordRef).Distinct(StringComparer.Ordinal).Count() == previous.Count + 1
            ? new(admin, previous) : throw Invalid();
    }
}
