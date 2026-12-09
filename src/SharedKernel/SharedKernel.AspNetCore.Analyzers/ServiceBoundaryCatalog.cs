using Microsoft.CodeAnalysis;

namespace SharedKernel.AspNetCore.Analyzers;

/// <summary>The services of a repository and the names that identify each of them as an HTTP destination.</summary>
internal sealed class ServiceBoundaryCatalog
{
    private static readonly SymbolDisplayFormat QualifiedNameFormat = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

    private readonly Dictionary<string, ServiceBoundary> _assemblies = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ServiceBoundary> _clientNamespaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ServiceBoundary> _clientTypes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ServiceBoundary> _constants = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ServiceBoundary> _exactResources = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ServiceBoundary> _resources = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Records one validated catalog value; returns false when another row already claimed it.</summary>
    /// <param name="kind">The kind of the value.</param>
    /// <param name="value">The value.</param>
    /// <param name="service">The service the value identifies.</param>
    /// <returns>True when the value was recorded.</returns>
    public bool TryAdd(ServiceBoundaryKind kind, string value, ServiceBoundary service)
    {
        var values = kind switch
        {
            ServiceBoundaryKind.Assembly => _assemblies,
            ServiceBoundaryKind.Resource => _resources,
            ServiceBoundaryKind.ResourceConstant => _constants,
            ServiceBoundaryKind.ClientNamespace => _clientNamespaces,
            _ => _clientTypes,
        };
        if (values.ContainsKey(value))
        {
            return false;
        }

        values.Add(value, service);
        if (kind == ServiceBoundaryKind.Resource)
        {
            _exactResources.Add(value, service);
            service.PrimaryResource ??= value;
        }

        return true;
    }

    /// <summary>Finds the service whose project has the given assembly name.</summary>
    /// <param name="assemblyName">The assembly name of the compilation.</param>
    /// <returns>The service, or null when the project belongs to none.</returns>
    public ServiceBoundary? FindSource(string? assemblyName) =>
        assemblyName is not null && _assemblies.TryGetValue(assemblyName, out var service) ? service : null;

    /// <summary>Finds the service that a URI host names, ignoring case as hosts do.</summary>
    /// <param name="host">The host of an absolute URI.</param>
    /// <returns>The service, or null when the host is no catalogued resource.</returns>
    public ServiceBoundary? FindHost(string host) => _resources.TryGetValue(host, out var service) ? service : null;

    /// <summary>Finds the service that a named client names; a client name must equal a resource name exactly.</summary>
    /// <param name="clientName">The name of an HTTP client.</param>
    /// <returns>The service, or null when the name is no catalogued resource.</returns>
    public ServiceBoundary? FindClientName(string clientName) =>
        _exactResources.TryGetValue(clientName, out var service) ? service : null;

    /// <summary>Finds the service that a catalogued resource-name field stands for.</summary>
    /// <param name="field">The referenced field.</param>
    /// <returns>The service, or null when the field is not catalogued.</returns>
    public ServiceBoundary? FindConstant(IFieldSymbol field)
    {
        if (_constants.Count == 0 || field.ContainingType is null)
        {
            return null;
        }

        var name = field.ContainingType.ToDisplayString(QualifiedNameFormat) + "." + field.Name;
        return _constants.TryGetValue(name, out var service) ? service : null;
    }

    /// <summary>Finds the service that a typed client calls, by its exact type or by its namespace.</summary>
    /// <param name="type">A type argument of a typed client registration.</param>
    /// <returns>The service, or null when neither the type nor a containing namespace is catalogued.</returns>
    public ServiceBoundary? FindClientType(ITypeSymbol type)
    {
        if (_clientTypes.TryGetValue(type.ToDisplayString(QualifiedNameFormat), out var typeOwner))
        {
            return typeOwner;
        }

        for (var current = type.ContainingNamespace; current is { IsGlobalNamespace: false }; current = current.ContainingNamespace)
        {
            if (_clientNamespaces.TryGetValue(current.ToDisplayString(), out var namespaceOwner))
            {
                return namespaceOwner;
            }
        }

        return null;
    }
}
