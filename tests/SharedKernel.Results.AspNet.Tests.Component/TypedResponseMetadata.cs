using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Metadata;

namespace SharedKernel.Results.AspNet.Tests.Component;

/// <summary>Reads the endpoint metadata a typed response declares, as minimal APIs do for a handler's return type.</summary>
internal static class TypedResponseMetadata
{
    /// <summary>Adds the metadata of <typeparamref name="TResponse"/> to the endpoint builder.</summary>
    /// <typeparam name="TResponse">The typed response.</typeparam>
    /// <param name="method">The handler method.</param>
    /// <param name="builder">The endpoint builder.</param>
    internal static void Populate<TResponse>(MethodInfo method, EndpointBuilder builder)
        where TResponse : IEndpointMetadataProvider => TResponse.PopulateMetadata(method, builder);
}
