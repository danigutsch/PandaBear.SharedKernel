using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.AspNetCore.Analyzers;

/// <summary>Recognises the framework HTTP client members whose arguments name a destination.</summary>
internal static class HttpSymbols
{
    private const string AddHttpClientMethodName = "AddHttpClient";
    private const string BaseAddressPropertyName = "BaseAddress";
    private const string CreateClientMethodName = "CreateClient";
    private const string HttpClientFactoryExtensionsTypeName = "HttpClientFactoryServiceCollectionExtensions";
    private const string HttpClientFactoryTypeName = "IHttpClientFactory";
    private const string HttpClientTypeName = "HttpClient";
    private const string HttpRequestMessageTypeName = "HttpRequestMessage";
    private const string MicrosoftDependencyInjectionNamespace = "Microsoft.Extensions.DependencyInjection";
    private const string RequestUriParameterName = "requestUri";
    private const string RequestUriPropertyName = "RequestUri";
    private const string SystemNetHttpNamespace = "System.Net.Http";

    /// <summary>The metadata name of the JSON request extensions of <c>HttpClient</c>.</summary>
    public const string HttpClientJsonExtensionsMetadataName = "System.Net.Http.Json.HttpClientJsonExtensions";

    /// <summary>Tests whether the method is a framework <c>AddHttpClient</c> registration.</summary>
    /// <param name="method">The invoked method.</param>
    /// <returns>True for a framework registration.</returns>
    public static bool IsAddHttpClient(IMethodSymbol method)
    {
        var definition = method.ReducedFrom ?? method;
        return string.Equals(definition.Name, AddHttpClientMethodName, StringComparison.Ordinal)
            && string.Equals(definition.ContainingType.Name, HttpClientFactoryExtensionsTypeName, StringComparison.Ordinal)
            && string.Equals(definition.ContainingNamespace.ToDisplayString(), MicrosoftDependencyInjectionNamespace, StringComparison.Ordinal);
    }

    /// <summary>Tests whether the method is <c>IHttpClientFactory.CreateClient(string)</c>.</summary>
    /// <param name="method">The invoked method.</param>
    /// <returns>True for the framework factory method.</returns>
    public static bool IsHttpClientFactoryCreateClient(IMethodSymbol method)
    {
        return string.Equals(method.Name, CreateClientMethodName, StringComparison.Ordinal)
            && string.Equals(method.ContainingType.Name, HttpClientFactoryTypeName, StringComparison.Ordinal)
            && string.Equals(method.ContainingNamespace.ToDisplayString(), SystemNetHttpNamespace, StringComparison.Ordinal)
            && method.Parameters.Length == 1
            && method.Parameters[0].Type.SpecialType == SpecialType.System_String
            && IsExactHttpClientType(method.ReturnType);
    }

    /// <summary>Tests whether the invocation sends a request through <c>HttpClient</c> or its JSON extensions.</summary>
    /// <param name="invocation">The invocation.</param>
    /// <param name="httpClientJsonExtensionsType">The JSON extensions type, or null when the compilation has none.</param>
    /// <returns>True for a request invocation.</returns>
    public static bool IsHttpClientRequestInvocation(
        IInvocationOperation invocation,
        INamedTypeSymbol? httpClientJsonExtensionsType)
    {
        if (IsExactHttpClientType(invocation.TargetMethod.ContainingType))
        {
            return true;
        }

        var definition = invocation.TargetMethod.ReducedFrom ?? invocation.TargetMethod;
        return definition.IsExtensionMethod
            && httpClientJsonExtensionsType is not null
            && SymbolEqualityComparer.Default.Equals(definition.ContainingType, httpClientJsonExtensionsType)
            && IsJsonRequestMethodName(definition.Name)
            && definition.Parameters.Length > 0
            && IsHttpClientType(definition.Parameters[0].Type);
    }

    /// <summary>Tests whether the parameter carries the destination of a request: a request URI or a request message.</summary>
    /// <param name="parameter">The parameter of a request invocation.</param>
    /// <returns>True for a destination parameter.</returns>
    public static bool IsRequestDestinationParameter(IParameterSymbol? parameter)
    {
        return IsRequestUriParameter(parameter) || IsHttpRequestMessageType(parameter?.Type);
    }

    /// <summary>Tests whether the parameter is a <c>requestUri</c> string or URI.</summary>
    /// <param name="parameter">The parameter.</param>
    /// <returns>True for a request URI parameter.</returns>
    public static bool IsRequestUriParameter(IParameterSymbol? parameter)
    {
        return parameter is not null
            && string.Equals(parameter.Name, RequestUriParameterName, StringComparison.Ordinal)
            && (parameter.Type.SpecialType == SpecialType.System_String || IsUriType(parameter.Type));
    }

    /// <summary>Tests whether the operation references <c>HttpRequestMessage.RequestUri</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <returns>True for the request URI property.</returns>
    public static bool IsHttpRequestUri(IOperation operation)
    {
        return operation is IPropertyReferenceOperation propertyReference
            && string.Equals(propertyReference.Property.Name, RequestUriPropertyName, StringComparison.Ordinal)
            && IsHttpRequestMessageType(propertyReference.Property.ContainingType);
    }

    /// <summary>Tests whether the operation references <c>HttpClient.BaseAddress</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <returns>True for the base address property.</returns>
    public static bool IsHttpClientBaseAddress(IOperation operation)
    {
        return operation is IPropertyReferenceOperation propertyReference
            && string.Equals(propertyReference.Property.Name, BaseAddressPropertyName, StringComparison.Ordinal)
            && IsHttpClientType(propertyReference.Property.ContainingType);
    }

    /// <summary>Tests whether the operation is nested in a framework <c>AddHttpClient</c> registration.</summary>
    /// <param name="operation">The operation.</param>
    /// <returns>True inside a registration.</returns>
    public static bool IsInsideAddHttpClient(IOperation operation)
    {
        for (var parent = operation.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is IInvocationOperation invocation && IsAddHttpClient(invocation.TargetMethod))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Tests whether the operation is nested in the creation of an <c>HttpRequestMessage</c>.</summary>
    /// <param name="operation">The operation.</param>
    /// <returns>True inside a request message creation.</returns>
    public static bool IsInsideHttpRequestMessageCreation(IOperation operation)
    {
        for (var parent = operation.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is IObjectCreationOperation objectCreation && IsHttpRequestMessageType(objectCreation.Type))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Tests whether the type is <c>HttpRequestMessage</c>.</summary>
    /// <param name="type">The type.</param>
    /// <returns>True for the framework request message.</returns>
    public static bool IsHttpRequestMessageType(ITypeSymbol? type)
    {
        return type is not null
            && string.Equals(type.Name, HttpRequestMessageTypeName, StringComparison.Ordinal)
            && string.Equals(type.ContainingNamespace?.ToDisplayString(), SystemNetHttpNamespace, StringComparison.Ordinal);
    }

    /// <summary>Tests whether the type is <c>System.Uri</c>.</summary>
    /// <param name="type">The type.</param>
    /// <returns>True for the framework URI type.</returns>
    public static bool IsUriType(ITypeSymbol? type)
    {
        return type is not null
            && string.Equals(type.Name, nameof(Uri), StringComparison.Ordinal)
            && string.Equals(type.ContainingNamespace?.ToDisplayString(), "System", StringComparison.Ordinal);
    }

    private static bool IsJsonRequestMethodName(string name)
    {
        return name is "GetFromJsonAsync"
            or "GetFromJsonAsAsyncEnumerable"
            or "PostAsJsonAsync"
            or "PutAsJsonAsync"
            or "PatchAsJsonAsync"
            or "DeleteFromJsonAsync";
    }

    private static bool IsHttpClientType(ITypeSymbol? type)
    {
        for (var current = type as INamedTypeSymbol; current is not null; current = current.BaseType)
        {
            if (IsExactHttpClientType(current))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsExactHttpClientType(ITypeSymbol? type)
    {
        return type is not null
            && string.Equals(type.Name, HttpClientTypeName, StringComparison.Ordinal)
            && string.Equals(type.ContainingNamespace?.ToDisplayString(), SystemNetHttpNamespace, StringComparison.Ordinal);
    }
}
