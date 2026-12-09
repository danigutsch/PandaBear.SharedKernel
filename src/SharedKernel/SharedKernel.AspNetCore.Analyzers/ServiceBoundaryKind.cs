namespace SharedKernel.AspNetCore.Analyzers;

/// <summary>What a service-boundary catalog row declares about its service.</summary>
internal enum ServiceBoundaryKind
{
    /// <summary>The name of the service in messages.</summary>
    Name,

    /// <summary>The assembly name of a project that belongs to the service.</summary>
    Assembly,

    /// <summary>A resource name: a service-discovery host and a named HTTP client.</summary>
    Resource,

    /// <summary>A fully qualified field that holds a resource name of the service.</summary>
    ResourceConstant,

    /// <summary>A namespace whose types, and those of its child namespaces, are HTTP clients of the service.</summary>
    ClientNamespace,

    /// <summary>A fully qualified type that is an HTTP client of the service.</summary>
    ClientType,
}
