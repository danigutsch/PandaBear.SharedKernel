using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>A private, versioned declaration of what the Radicale smoke check proves through the ingress, without any credential of its own.</summary>
/// <param name="Origin">The ingress origin that clients use.</param>
/// <param name="Shared">The shared collection outside every principal home, as segments such as <c>shared/family</c>.</param>
/// <param name="Link">The name under which the shared collection is linked into every home.</param>
/// <param name="Canary">The file name of the event that the configuration lane plants in the shared collection.</param>
/// <param name="Collections">The collection names that the configuration lane renders in every home.</param>
/// <param name="Accounts">The accounts whose login is exercised, in name order.</param>
internal sealed record RadicaleSmokeSite(Uri Origin, IReadOnlyList<string> Shared, string Link, string Canary, IReadOnlyList<string> Collections, IReadOnlyList<RadicaleSmokeAccount> Accounts)
{
    /// <summary>Reads and validates the whole declaration before any credential is read or any request is made.</summary>
    /// <exception cref="FormatException">The declaration is oversized, incomplete, ambiguous, unsafe or contains an unknown or unsupported value.</exception>
    internal static async Task<RadicaleSmokeSite> Read(string path, CancellationToken ct)
    {
        var root = await SmokeDeclaration.Root(path, ["version", "origin", "shared", "link", "canary", "accounts"], ["collections"], ct).ConfigureAwait(false);
        var shared = Text(root["shared"]).Split('/').Select(static part => Segment(part)).ToArray();
        var collections = root.TryGetValue("collections", out var names) ? Items(names).Select(static name => SmokeDeclaration.Identifier(name, "A collection name")).ToArray() : [];
        var accounts = Items(root["accounts"]).Select(static node => SmokeDeclaration.BreakGlass(node)).Select(static glass => new RadicaleSmokeAccount(glass.User, glass.PasswordReference))
            .OrderBy(static account => account.User, StringComparer.Ordinal).ToArray();
        return shared.Length is 0 or > 4 || accounts.Length == 0 || accounts.Select(static account => account.User).Distinct(StringComparer.Ordinal).Count() != accounts.Length
            || accounts.Select(static account => account.PasswordReference).Distinct(StringComparer.Ordinal).Count() != accounts.Length
            || collections.Distinct(StringComparer.Ordinal).Count() != collections.Length
                ? throw new FormatException("shared must name one to four segments, accounts must list at least one account, and each user, password reference and collection must appear once.")
                : new(SmokeDeclaration.Origin(root["origin"]), shared, SmokeDeclaration.Identifier(root["link"], "link"), SmokeDeclaration.Identifier(root["canary"], "canary"), collections, accounts);
    }

    private static string Segment(string text)
        => text is { Length: > 0 and <= 128 } && text.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') && text is not ("." or "..")
            ? text : throw new FormatException("A shared collection segment is invalid.");
}
