namespace SharedKernel.AspNetCore.Analyzers.Tests.Unit;

/// <summary>Builds analyzer input sources for the production API HTTP analyzer tests.</summary>
internal static class ServiceBoundaryTestData
{
    /// <summary>Wraps statements in a registration method that offers the HTTP collaborators the analyzer inspects.</summary>
    public static string ConfigureSource(string statements)
    {
        return $$"""
            using System.Net.Http.Json;

            namespace Contoso.Orders.Api;

            public sealed class RoutePath
            {
                public static implicit operator string(RoutePath path) => "v1";
            }

            public sealed class RelativeEndpoint
            {
                public static Uri operator +(Uri baseUri, RelativeEndpoint endpoint) => baseUri;
            }

            public sealed class EndpointSettings
            {
                public Uri BaseAddress { get; set; } = new Uri("https://provider.example");
            }

            public static class Registration
            {
                public static void Configure(
                    HttpClient client,
                    ServiceCollection services,
                    IHttpClientFactory factory,
                    HttpRequestMessage otherRequest,
                    Uri runtimeUri,
                    string configured,
                    bool flag,
                    UriKind kind)
                {
                    {{statements}}
                }
            }
            """;
    }

    /// <summary>Registers a typed client declared in the given contract namespace.</summary>
    public static string TypedClientSource(string contractNamespace)
    {
        return $$"""
            namespace {{contractNamespace}}
            {
                public interface ITourClient
                {
                }

                public sealed class TourClient : ITourClient
                {
                }
            }

            namespace Contoso.Hosting
            {
                public static class Registration
                {
                    public static void Configure(ServiceCollection services)
                    {
                        services.AddHttpClient<{{contractNamespace}}.ITourClient, {{contractNamespace}}.TourClient>();
                    }
                }
            }
            """;
    }
}
