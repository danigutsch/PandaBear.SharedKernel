namespace SharedKernel.AspNetCore.Analyzers.Tests.Unit;

/// <summary>Support source compiled alongside analyzer test inputs.</summary>
internal static class ServiceBoundaryTestSupport
{
    /// <summary>C# source of the support types referenced by analyzer test inputs.</summary>
    public const string Source = """
        using System;
        using System.Net.Http;

        namespace Demo
        {
            public sealed class ServiceCollection
            {
            }
        }

        namespace System.Net.Http
        {
            public interface IHttpClientFactory
            {
                HttpClient CreateClient(string name);
            }
        }

        namespace Microsoft.Extensions.DependencyInjection
        {
            public static class HttpClientFactoryServiceCollectionExtensions
            {
                public static object AddHttpClient(this Demo.ServiceCollection services, string name)
                {
                    throw new NotSupportedException();
                }

                public static object AddHttpClient(this Demo.ServiceCollection services, string name, Action<HttpClient> configureClient)
                {
                    throw new NotSupportedException();
                }

                public static object AddHttpClient<TClient, TImplementation>(this Demo.ServiceCollection services)
                    where TImplementation : TClient
                {
                    throw new NotSupportedException();
                }

                public static object AddHttpClient<TClient, TImplementation>(this Demo.ServiceCollection services, Action<HttpClient> configureClient)
                    where TImplementation : TClient
                {
                    throw new NotSupportedException();
                }
            }
        }

        namespace Contoso.Invoicing
        {
            public interface IInvoicingApiClient
            {
            }

            public sealed class InvoicingApiClient : IInvoicingApiClient
            {
            }
        }

        namespace Contoso.Resources
        {
            public static class ResourceNames
            {
                public const string OrdersApi = "orders-api";
                public const string BillingApi = "billing-api";
                public const string IdentityProvider = "identity-provider";
                public const string ObjectStorage = "object-storage";
                public const string OpenTelemetryCollector = "opentelemetry-collector";
            }
        }
        """;

    /// <summary>C# source of the fixture types alone, for inputs that use the real framework HTTP client factory.</summary>
    public const string FrameworkSource = """
        namespace Demo
        {
            public sealed class ServiceCollection
            {
            }
        }

        namespace Contoso.Invoicing
        {
            public interface IInvoicingApiClient
            {
            }

            public sealed class InvoicingApiClient : IInvoicingApiClient
            {
            }
        }

        namespace Contoso.Resources
        {
            public static class ResourceNames
            {
                public const string OrdersApi = "orders-api";
                public const string BillingApi = "billing-api";
                public const string IdentityProvider = "identity-provider";
                public const string ObjectStorage = "object-storage";
                public const string OpenTelemetryCollector = "opentelemetry-collector";
            }
        }
        """;
}
