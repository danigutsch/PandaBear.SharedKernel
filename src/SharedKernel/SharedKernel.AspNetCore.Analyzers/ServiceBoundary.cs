namespace SharedKernel.AspNetCore.Analyzers;

/// <summary>A service listed in the service-boundary catalog.</summary>
/// <param name="id">The identifier the catalog rows use.</param>
internal sealed class ServiceBoundary(string id)
{
    /// <summary>Gets the identifier the catalog rows use.</summary>
    public string Id { get; } = id;

    /// <summary>Gets or sets the name used in messages; the identifier when the catalog gives none.</summary>
    public string DisplayName { get; set; } = id;

    /// <summary>Gets or sets the first resource name of the service, which messages show and a resource constant stands for.</summary>
    public string? PrimaryResource { get; set; }

    /// <summary>Gets the name of the service as a destination, with its primary resource when it has one.</summary>
    public string DestinationDisplayName => PrimaryResource is null ? DisplayName : $"{DisplayName} ('{PrimaryResource}')";
}
