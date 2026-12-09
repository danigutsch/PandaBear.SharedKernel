using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.AspNetCore.Analyzers;

/// <summary>Reports the HTTP client registrations, requests and assignments of one service that name another service.</summary>
/// <param name="catalog">The service-boundary catalog.</param>
/// <param name="source">The service the analyzed project belongs to.</param>
/// <param name="httpClientJsonExtensionsType">The JSON request extensions type, or null when the compilation has none.</param>
internal sealed class HttpCallSites(
    ServiceBoundaryCatalog catalog,
    ServiceBoundary source,
    INamedTypeSymbol? httpClientJsonExtensionsType)
{
    private readonly DestinationResolver _resolver = new(catalog, source);

    /// <summary>Checks a client registration, a named-client creation or a request.</summary>
    /// <param name="context">The invocation being analyzed.</param>
    public void AnalyzeInvocation(OperationAnalysisContext context)
    {
        if (context.Operation is not IInvocationOperation invocation)
        {
            return;
        }

        var destinations = new Dictionary<ServiceBoundary, Location>();
        if (HttpSymbols.IsAddHttpClient(invocation.TargetMethod))
        {
            CollectRegistration(invocation, destinations);
        }
        else if (HttpSymbols.IsHttpClientFactoryCreateClient(invocation.TargetMethod))
        {
            CollectArguments(invocation, static _ => true, DestinationResolutionMode.NamedClient, destinations);
        }
        else if (HttpSymbols.IsHttpClientRequestInvocation(invocation, httpClientJsonExtensionsType))
        {
            CollectArguments(
                invocation,
                static argument => HttpSymbols.IsRequestDestinationParameter(argument.Parameter),
                DestinationResolutionMode.RequestUri,
                destinations);
        }

        foreach (var destination in destinations)
        {
            Report(context, destination.Key, destination.Value);
        }
    }

    /// <summary>Checks an assignment to a base address or a request URI that no registration or request creation already covers.</summary>
    /// <param name="context">The assignment being analyzed.</param>
    public void AnalyzeAssignment(OperationAnalysisContext context)
    {
        if (context.Operation is not IAssignmentOperation assignment)
        {
            return;
        }

        var isBaseAddress = HttpSymbols.IsHttpClientBaseAddress(assignment.Target);
        var isRequestUri = HttpSymbols.IsHttpRequestUri(assignment.Target);
        if ((!isBaseAddress && !isRequestUri)
            || (isBaseAddress && HttpSymbols.IsInsideAddHttpClient(assignment))
            || (isRequestUri && HttpSymbols.IsInsideHttpRequestMessageCreation(assignment)))
        {
            return;
        }

        var destination = _resolver.Resolve(
            assignment.Value,
            isBaseAddress ? DestinationResolutionMode.BaseAddress : DestinationResolutionMode.RequestUri);
        if (destination is not null)
        {
            Report(context, destination, assignment.Value.Syntax.GetLocation());
        }
    }

    private void CollectRegistration(IInvocationOperation invocation, Dictionary<ServiceBoundary, Location> destinations)
    {
        foreach (var typeArgument in invocation.TargetMethod.TypeArguments)
        {
            if (catalog.FindClientType(typeArgument) is { } typeDestination)
            {
                destinations[typeDestination] = invocation.Syntax.GetLocation();
            }
        }

        foreach (var argument in invocation.Arguments)
        {
            if (argument.Parameter?.Type.SpecialType == SpecialType.System_String)
            {
                Collect(argument.Value, argument.Value.Syntax.GetLocation(), DestinationResolutionMode.NamedClient, destinations);
            }

            CollectBaseAddresses(argument.Value, destinations);
        }
    }

    private void CollectArguments(
        IInvocationOperation invocation,
        Func<IArgumentOperation, bool> isDestination,
        DestinationResolutionMode resolutionMode,
        Dictionary<ServiceBoundary, Location> destinations)
    {
        foreach (var argument in invocation.Arguments.Where(isDestination))
        {
            Collect(argument.Value, argument.Value.Syntax.GetLocation(), resolutionMode, destinations);
        }
    }

    private void CollectBaseAddresses(IOperation operation, Dictionary<ServiceBoundary, Location> destinations)
    {
        if (operation is IAssignmentOperation assignment && HttpSymbols.IsHttpClientBaseAddress(assignment.Target))
        {
            Collect(assignment.Value, assignment.Value.Syntax.GetLocation(), DestinationResolutionMode.BaseAddress, destinations);
        }

        foreach (var child in operation.ChildOperations)
        {
            CollectBaseAddresses(child, destinations);
        }
    }

    private void Collect(
        IOperation operation,
        Location location,
        DestinationResolutionMode resolutionMode,
        Dictionary<ServiceBoundary, Location> destinations)
    {
        if (_resolver.Resolve(operation, resolutionMode) is { } destination)
        {
            destinations[destination] = location;
        }
    }

    private void Report(OperationAnalysisContext context, ServiceBoundary destination, Location location)
    {
        if (ReferenceEquals(destination, source))
        {
            return;
        }

        context.ReportDiagnostic(
            Diagnostic.Create(
                ServiceBoundaryDiagnostics.HttpRule,
                location,
                source.DisplayName,
                destination.DestinationDisplayName));
    }
}
