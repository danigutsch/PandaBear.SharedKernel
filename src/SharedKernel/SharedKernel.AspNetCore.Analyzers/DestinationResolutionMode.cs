namespace SharedKernel.AspNetCore.Analyzers;

/// <summary>The position an expression is resolved for, which decides what counts as naming a service.</summary>
internal enum DestinationResolutionMode
{
    /// <summary>The name of a named HTTP client: an exact resource name or a catalogued resource constant.</summary>
    NamedClient,

    /// <summary>A base address: an absolute URI authority or a catalogued resource constant.</summary>
    BaseAddress,

    /// <summary>A request URI: only an absolute URI authority.</summary>
    RequestUri,
}
