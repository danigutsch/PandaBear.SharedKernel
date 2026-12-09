using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>The optional <c>storeProofs</c> section of a smoke declaration: a metrics store and the instant queries that must hold.</summary>
/// <param name="Store">The store's HTTP endpoint, with an optional base path.</param>
/// <param name="BearerRef">The environment variable that holds the store's bearer credential, or <see langword="null"/> when the store is open.</param>
/// <param name="Proofs">The queries, each named once.</param>
internal sealed record StoreProofs(Uri Store, string? BearerRef, IReadOnlyList<StoreProof> Proofs)
{
    private const int MaximumProofs = 32;
    private const int MaximumQuery = 2000;
    private const int MaximumFailure = 300;

    /// <summary>Reads and validates the section.</summary>
    /// <exception cref="FormatException">The section is incomplete, holds an unknown key, an unsafe endpoint, a bad comparison or a repeated name.</exception>
    internal static StoreProofs Read(YamlValue node)
    {
        var fields = Fields(node, ["store", "queries"], ["bearerRef"]);
        var proofs = Items(fields["queries"]).Select(Proof).ToArray();
        return proofs.Length is > 0 and <= MaximumProofs && proofs.Select(static proof => proof.Name).Distinct(StringComparer.Ordinal).Count() == proofs.Length
            ? new(Endpoint(fields["store"]), fields.TryGetValue("bearerRef", out var reference) ? SmokeDeclaration.Reference(reference) : null, proofs)
            : throw new FormatException("storeProofs.queries must list between one and 32 queries, each name once.");
    }

    private static Uri Endpoint(YamlValue value)
        => Uri.TryCreate(Text(value), UriKind.Absolute, out var uri) && uri.Host.Length > 0 && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
            && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
                ? uri
                : throw new FormatException("storeProofs.store must be https, or http only for a loopback address, without credentials, query or fragment.");

    private static StoreProof Proof(YamlValue node)
    {
        var fields = Fields(node, "name", "query", "expect", "failure");
        var query = Text(fields["query"]);
        var failure = Text(fields["failure"]);
        return query.Length <= MaximumQuery && failure.Length <= MaximumFailure
            ? new(SmokeDeclaration.Identifier(fields["name"], "A store proof name"), query, StoreProofComparison.Parse(Text(fields["expect"])), failure)
            : throw new FormatException("A store proof query is limited to 2000 characters and its failure message to 300.");
    }
}
