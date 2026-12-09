namespace SharedKernel.Inventory.Tool;

/// <summary>One declared question for a metrics store and the answer that proves the site healthy.</summary>
/// <param name="Name">The identifier that the report names.</param>
/// <param name="Query">The instant expression sent to the store.</param>
/// <param name="Expect">What every returned series must satisfy.</param>
/// <param name="Failure">The site's words for what a failure means.</param>
internal sealed record StoreProof(string Name, string Query, StoreProofComparison Expect, string Failure);
