namespace SharedKernel.Documentation;

/// <summary>An application in the data ownership catalog.</summary>
/// <param name="Id">The stable node identifier.</param>
/// <param name="Label">The application name.</param>
/// <param name="Boundary">The trust boundary of the application.</param>
/// <param name="Audiences">The audiences, by trust boundary identifier, that the application serves.</param>
/// <param name="State">The lifecycle of the application.</param>
internal sealed record DataOwnershipCatalogService(string Id, string Label, string Boundary, string[] Audiences, string State);
