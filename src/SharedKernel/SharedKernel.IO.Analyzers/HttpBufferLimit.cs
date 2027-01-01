using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.IO.Analyzers;

/// <summary>Recognizes a member that gives the HTTP buffer a limit: on the client before the request, or on the content before the read.</summary>
internal static class HttpBufferLimit
{
    /// <summary>Returns whether the member sets a limit for the HTTP buffer.</summary>
    /// <param name="root">The body of the member.</param>
    public static bool IsSetIn(IOperation root) =>
        root.DescendantsAndSelf().Any(static operation => operation switch
        {
            ISimpleAssignmentOperation { Target: IPropertyReferenceOperation { Property: { Name: "MaxResponseContentBufferSize" } property } } =>
                IsHttp(property.ContainingType, "HttpClient"),
            IInvocationOperation { TargetMethod: { Name: "LoadIntoBufferAsync", Parameters: { Length: > 0 } parameters } method } =>
                parameters[0].Type.SpecialType == SpecialType.System_Int64 && IsHttp(method.ContainingType, "HttpContent"),
            _ => false,
        });

    private static bool IsHttp(INamedTypeSymbol type, string name) =>
        type.Name == name && type.ContainingNamespace.ToDisplayString() == "System.Net.Http";
}
