using System.Globalization;

namespace SharedKernel.AspNetCore.Analyzers.Tests.Unit;

/// <summary>Verifies which HTTP client registrations, requests and assignments name another catalogued service.</summary>
public sealed class ServiceBoundaryHttpAnalyzerTests
{
    [Fact]
    public void Supported_diagnostics_are_the_service_boundary_rule_and_its_catalog_rule()
    {
        // Arrange
        var analyzer = new ServiceBoundaryHttpAnalyzer();

        // Act
        var diagnosticIds = analyzer.SupportedDiagnostics.Select(static descriptor => descriptor.Id).ToArray();

        // Assert
        diagnosticIds.ShouldBe([ServiceBoundaryTestHarness.HttpRuleId, ServiceBoundaryTestHarness.CatalogRuleId]);
    }

    [Fact]
    public async Task Orders_to_billing_hosted_invoicing_typed_registration_reports_the_destination_and_remediation()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(ServiceCollection services)
                {
                    services.AddHttpClient<IInvoicingApiClient, InvoicingApiClient>(
                        client => client.BaseAddress = new Uri($"https+http://{ResourceNames.BillingApi}"));
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        message.ShouldContain("Billing API ('billing-api')", StringComparison.Ordinal);
        message.ShouldContain("versioned integration event", StringComparison.Ordinal);
        message.ShouldContain("explicit gRPC", StringComparison.Ordinal);
        message.ShouldContain("in-process module call", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Management_invoicing_typed_client_is_classified_only_in_billingued_services()
    {
        // Arrange
        const string source = """
            namespace Contoso.Invoicing.Contracts.Http
            {
                public interface IInvoicingManagementClient
                {
                }

                public sealed class InvoicingManagementClient : IInvoicingManagementClient
                {
                }
            }

            namespace Contoso.Orders.Api
            {
                public static class Registration
                {
                    public static void Configure(ServiceCollection services)
                    {
                        services.AddHttpClient<Contoso.Invoicing.Contracts.Http.IInvoicingManagementClient, Contoso.Invoicing.Contracts.Http.InvoicingManagementClient>();
                    }
                }
            }
            """;

        // Act
        var productionDiagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);
        var managementDiagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(
            source,
            assemblyName: "Contoso.Management.Web");

        // Assert
        productionDiagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
        managementDiagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("IInvoicingManagementClient", "NeutralManagementInvoicingClient")]
    [InlineData("InvoicingManagementClient", "InvoicingManagementClient")]
    public async Task Management_invoicing_typed_client_names_are_classified_independently(
        string clientType,
        string implementationType)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(clientType);
        ArgumentException.ThrowIfNullOrWhiteSpace(implementationType);
        var source = $$"""
            namespace Contoso.Invoicing.Contracts.Http
            {
                public interface IInvoicingManagementClient
                {
                }

                public sealed class InvoicingManagementClient : IInvoicingManagementClient
                {
                }

                public sealed class NeutralManagementInvoicingClient : IInvoicingManagementClient
                {
                }
            }

            namespace Contoso.Orders.Api
            {
                public static class Registration
                {
                    public static void Configure(ServiceCollection services)
                    {
                        services.AddHttpClient<Contoso.Invoicing.Contracts.Http.{{clientType}}, Contoso.Invoicing.Contracts.Http.{{implementationType}}>();
                    }
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Theory]
    [InlineData("client.BaseAddress = new Uri(\"https+http://billing-api\");")]
    [InlineData("const string Destination = ResourceNames.BillingApi; client.BaseAddress = new Uri(Destination);")]
    [InlineData("var destination = ResourceNames.BillingApi; var uri = new Uri($\"https+http://{destination}\"); client.BaseAddress = uri;")]
    [InlineData("var destination = new Uri($\"https+http://{ResourceNames.BillingApi}/v1/settings\"); client.BaseAddress = destination;")]
    public async Task Base_address_resolves_literals_constants_aliases_and_interpolated_aspire_uris(string statement)
    {
        // Arrange
        var source = $$"""
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    {{statement}}
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task Interpolated_URI_resolves_a_static_authority_alias()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    var host = "billing-api";
                    client.BaseAddress = new Uri($"https+http://{host}");
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task Repository_resource_tokens_in_a_URI_path_are_not_destinations()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    client.BaseAddress = new Uri($"https://provider.example/{ResourceNames.BillingApi}");
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Repository_resource_aliases_in_concatenated_URI_paths_are_not_destinations()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    var path = ResourceNames.BillingApi;
                    client.BaseAddress = new Uri("https://provider.example/" + path);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Composed_URI_resolves_a_static_prefix_alias()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    var prefix = "https+http://";
                    client.BaseAddress = new Uri(prefix + ResourceNames.BillingApi);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task Composed_URI_does_not_guess_a_runtime_configured_prefix()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client, string configuredPrefix)
                {
                    client.BaseAddress = new Uri(configuredPrefix + ResourceNames.BillingApi);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Composed_URI_resolves_a_repeated_static_local_component()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    var slash = "/";
                    client.BaseAddress = new Uri("https:" + slash + slash + ResourceNames.BillingApi);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task An_own_resource_branch_does_not_mask_a_cross_API_destination()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client, bool useOrders)
                {
                    var destination = useOrders ? ResourceNames.OrdersApi : ResourceNames.BillingApi;
                    client.BaseAddress = new Uri($"https+http://{destination}");
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task Named_add_HTTP_client_resolves_a_repository_resource_name_alias()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(ServiceCollection services)
                {
                    const string ClientName = ResourceNames.BillingApi;
                    services.AddHttpClient(ClientName);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Theory]
    [InlineData("services.AddHttpClient($\"provider-{ResourceNames.BillingApi}\");")]
    [InlineData("services.AddHttpClient($\"{ResourceNames.BillingApi}-backup\");")]
    public async Task Composed_named_clients_require_an_exact_repository_resource_name(string statement)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(statement);
        var source = $$"""
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(ServiceCollection services)
                {
                    {{statement}}
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("services.AddHttpClient(\"https://billing-api\");")]
    [InlineData("_ = factory.CreateClient(\"https://billing-api\");")]
    [InlineData("services.AddHttpClient(\" BILLING-API \");")]
    [InlineData("_ = factory.CreateClient(\"Billing-Api\");")]
    [InlineData("var name = \" BILLING-API \"; _ = factory.CreateClient($\"{name}\");")]
    [InlineData("var name = \"Billing-Api\"; services.AddHttpClient($\"{name}\");")]
    public async Task Non_exact_named_clients_are_not_destinations(string statement)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(statement);
        var source = $$"""
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(ServiceCollection services, IHttpClientFactory factory)
                {
                    {{statement}}
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("true ? \"https+http://orders-api\" : \"https+http://billing-api\"")]
    [InlineData("\"https+http://orders-api\" ?? \"https+http://billing-api\"")]
    public async Task Unreachable_cross_API_branches_are_not_destinations(string destination)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        var source = $$"""
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    client.BaseAddress = new Uri({{destination}});
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Definitely_non_null_local_coalesce_fallback_is_not_a_destination()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    string? destination = "https+http://orders-api";
                    client.BaseAddress = new Uri(destination ?? "https+http://billing-api");
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Definitely_non_null_URI_local_coalesce_fallback_is_not_a_destination()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    Uri? destination = new Uri("https+http://orders-api");
                    client.BaseAddress = destination ?? new Uri("https+http://billing-api");
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Try_cast_coalesce_fallback_remains_reachable()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    object value = new object();
                    client.BaseAddress = value as Uri ?? new Uri("https+http://billing-api");
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Theory]
    [InlineData("false ? \"https+http://orders-api\" : \"https+http://billing-api\"")]
    [InlineData("(string?)null ?? \"https+http://billing-api\"")]
    public async Task Reachable_cross_API_branches_remain_destinations(string destination)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        var source = $$"""
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    client.BaseAddress = new Uri({{destination}});
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task Exact_interpolated_named_client_remains_a_destination()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(ServiceCollection services)
                {
                    services.AddHttpClient($"{ResourceNames.BillingApi}");
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Theory]
    [InlineData("services.AddHttpClient($\"{ResourceNames.BillingApi,20}\");")]
    [InlineData("client.BaseAddress = new Uri($\"https+http://{ResourceNames.BillingApi:ignored}\");")]
    public async Task Aligned_or_formatted_interpolations_are_not_resolved_as_exact_destinations(string statement)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(statement);
        var source = $$"""
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(ServiceCollection services, HttpClient client)
                {
                    {{statement}}
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Base_address_URI_relative_component_is_not_a_destination()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    client.BaseAddress = new Uri(new Uri("https://provider.example"), ResourceNames.BillingApi);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("v1/settings")]
    [InlineData("/v1/settings")]
    [InlineData("?page=1")]
    [InlineData("#settings")]
    public async Task Base_address_URI_internal_base_authority_remains_a_destination(string relativePath)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        var source = $$"""
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    client.BaseAddress = new Uri(
                        new Uri($"https+http://{ResourceNames.BillingApi}"),
                        "{{relativePath}}");
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task Base_address_URI_kind_relative_component_keeps_the_internal_base_destination()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    client.BaseAddress = new Uri(
                        new Uri($"https+http://{ResourceNames.BillingApi}"),
                        new Uri("v1/settings", UriKind.Relative));
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task URI_kind_relative_rejects_an_absolute_destination_before_it_is_reachable()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    client.BaseAddress = new Uri("https+http://billing-api", UriKind.Relative);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("\"https://provider.example/v1/settings\"")]
    [InlineData("configuredEndpoint")]
    public async Task Two_argument_URI_absolute_and_runtime_overrides_are_not_guessed(string overrideExpression)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(overrideExpression);
        var source = $$"""
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client, string configuredEndpoint)
                {
                    client.BaseAddress = new Uri(
                        new Uri($"https+http://{ResourceNames.BillingApi}"),
                        {{overrideExpression}});
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("\"//provider.example\"")]
    [InlineData("\"\\\\/provider.example\"")]
    [InlineData("new Uri(\"//provider.example\", UriKind.Relative)")]
    [InlineData("new Uri(\"//provider.example\", UriKind.RelativeOrAbsolute)")]
    [InlineData("networkPath")]
    public async Task Two_argument_URI_network_path_overrides_replace_the_base_authority(string overrideExpression)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(overrideExpression);
        var source = $$"""
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    var networkPath = "//provider.example";
                    client.BaseAddress = new Uri(new Uri("https://billing-api"), {{overrideExpression}});
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Typed_add_HTTP_client_resolves_the_known_invoicing_client_symbol()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(ServiceCollection services)
                {
                    services.AddHttpClient<IInvoicingApiClient, InvoicingApiClient>();
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task Typed_clients_with_only_a_similar_name_are_not_guessed()
    {
        // Arrange
        const string source = """
            namespace Fabrikam
            {
                public interface IInvoicingApiClient
                {
                }

                public sealed class InvoicingApiClient : IInvoicingApiClient
                {
                }
            }

            namespace Contoso.Orders.Api
            {
                public static class Registration
                {
                    public static void Configure(ServiceCollection services)
                    {
                        services.AddHttpClient<Fabrikam.IInvoicingApiClient, Fabrikam.InvoicingApiClient>();
                    }
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task HTTP_client_factory_create_client_resolves_a_named_internal_client()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class ClientFactory
            {
                public static HttpClient Create(IHttpClientFactory factory)
                {
                    var clientName = ResourceNames.BillingApi;
                    return factory.CreateClient(clientName);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task Unrelated_HTTP_client_factory_types_are_not_guessed()
    {
        // Arrange
        const string source = """
            namespace Fabrikam
            {
                public interface IHttpClientFactory
                {
                    HttpClient CreateClient(string name);
                }
            }

            namespace Contoso.Orders.Api
            {
                public static class ClientFactory
                {
                    public static HttpClient Create(Fabrikam.IHttpClientFactory factory)
                    {
                        return factory.CreateClient(ResourceNames.BillingApi);
                    }
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Direct_HTTP_client_call_resolves_a_URI_alias()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class InvoicingReader
            {
                public static Task<HttpResponseMessage> Read(HttpClient client)
                {
                    var resource = ResourceNames.BillingApi;
                    var destination = new Uri($"https+http://{resource}/v1/settings");
                    return client.GetAsync(destination);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Theory]
    [InlineData("return client.GetAsync(ResourceNames.BillingApi);")]
    [InlineData("var request = new HttpRequestMessage(HttpMethod.Get, ResourceNames.BillingApi); return client.SendAsync(request);")]
    [InlineData("var request = new HttpRequestMessage { RequestUri = new Uri(ResourceNames.BillingApi, UriKind.Relative) }; return client.SendAsync(request);")]
    public async Task Relative_resource_name_request_uris_are_not_destinations(string statement)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(statement);
        var source = $$"""
            namespace Contoso.Orders.Api;

            public static class InvoicingReader
            {
                public static Task<HttpResponseMessage> Read(HttpClient client)
                {
                    {{statement}}
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("var request = new HttpRequestMessage(HttpMethod.Get, new Uri($\"https+http://{ResourceNames.BillingApi}/v1/settings\"));")]
    [InlineData("var request = new HttpRequestMessage { RequestUri = new Uri($\"https+http://{ResourceNames.BillingApi}/v1/settings\") };")]
    [InlineData("var request = new HttpRequestMessage(); request.RequestUri = new Uri($\"https+http://{ResourceNames.BillingApi}/v1/settings\");")]
    public async Task Send_resolves_known_HTTP_request_message_destinations(string requestDeclaration)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(requestDeclaration);
        var source = $$"""
            namespace Contoso.Orders.Api;

            public static class InvoicingReader
            {
                public static Task<HttpResponseMessage> Read(HttpClient client)
                {
                    {{requestDeclaration}}
                    return client.SendAsync(request);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task Unrelated_HTTP_request_message_mutation_preserves_the_known_destination()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class InvoicingReader
            {
                public static Task<HttpResponseMessage> Read(HttpClient client)
                {
                    var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"https+http://{ResourceNames.BillingApi}/v1/settings"));
                    request.Method = HttpMethod.Post;
                    return client.SendAsync(request);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Theory]
    [InlineData("new Uri(\"https://provider.example\")")]
    [InlineData("new Uri(configuredEndpoint)")]
    public async Task Request_initializer_overrides_replace_the_constructor_destination(string overrideExpression)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(overrideExpression);
        var source = $$"""
            namespace Contoso.Orders.Api;

            public static class InvoicingReader
            {
                public static Task<HttpResponseMessage> Read(HttpClient client, string configuredEndpoint)
                {
                    var request = new HttpRequestMessage(HttpMethod.Get, "https://billing-api")
                    {
                        RequestUri = {{overrideExpression}}
                    };
                    return client.SendAsync(request);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Request_initializer_cross_API_destination_replaces_the_external_constructor_destination()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class InvoicingReader
            {
                public static Task<HttpResponseMessage> Read(HttpClient client)
                {
                    var request = new HttpRequestMessage(HttpMethod.Get, "https://provider.example")
                    {
                        RequestUri = new Uri("https://billing-api")
                    };
                    return client.SendAsync(request);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task Runtime_request_URI_mutation_through_an_alias_invalidates_the_original_destination()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class InvoicingReader
            {
                public static Task<HttpResponseMessage> Read(HttpClient client, string configuredEndpoint)
                {
                    var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"https+http://{ResourceNames.BillingApi}/v1/settings"));
                    var alias = request;
                    alias.RequestUri = new Uri(configuredEndpoint);
                    return client.SendAsync(request);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Alias_mutation_does_not_invalidate_a_request_reassigned_after_alias_capture()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class InvoicingReader
            {
                public static Task<HttpResponseMessage> Read(HttpClient client, string configuredEndpoint)
                {
                    var request = new HttpRequestMessage();
                    var alias = request;
                    request = new HttpRequestMessage(HttpMethod.Get, new Uri($"https+http://{ResourceNames.BillingApi}/v1/settings"));
                    alias.RequestUri = new Uri(configuredEndpoint);
                    return client.SendAsync(request);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task Runtime_request_URI_mutation_through_two_definite_aliases_invalidates_the_original_destination()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class InvoicingReader
            {
                public static Task<HttpResponseMessage> Read(HttpClient client, string configuredEndpoint)
                {
                    var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"https+http://{ResourceNames.BillingApi}/v1/settings"));
                    var firstAlias = request;
                    var secondAlias = firstAlias;
                    secondAlias.RequestUri = new Uri(configuredEndpoint);
                    return client.SendAsync(request);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Request_alias_reassigned_away_before_mutation_does_not_invalidate_the_original_destination()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class InvoicingReader
            {
                public static Task<HttpResponseMessage> Read(HttpClient client, string configuredEndpoint)
                {
                    var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"https+http://{ResourceNames.BillingApi}/v1/settings"));
                    var alias = request;
                    alias = new HttpRequestMessage();
                    alias.RequestUri = new Uri(configuredEndpoint);
                    return client.SendAsync(request);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task HTTP_request_message_destinations_reassigned_from_runtime_configuration_are_not_guessed()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class InvoicingReader
            {
                public static Task<HttpResponseMessage> Read(HttpClient client, string configuredEndpoint)
                {
                    var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"https+http://{ResourceNames.BillingApi}/v1/settings"));
                    request.RequestUri = new Uri(configuredEndpoint);
                    return client.SendAsync(request);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("client.BaseAddress ??= new Uri($\"https+http://{ResourceNames.BillingApi}\");")]
    [InlineData("var request = new HttpRequestMessage(); request.RequestUri ??= new Uri($\"https+http://{ResourceNames.BillingApi}\");")]
    public async Task Coalesce_assignments_resolve_known_HTTP_destinations(string statement)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(statement);
        var source = $$"""
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    {{statement}}
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task Relative_request_paths_that_match_resource_values_are_not_destinations()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class InvoicingReader
            {
                public static Task<HttpResponseMessage> Read(HttpClient client)
                {
                    return client.GetAsync("billing-api");
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Unrelated_HTTP_client_extensions_are_not_treated_as_requests()
    {
        // Arrange
        const string source = """
            namespace System.Net.Http
            {
                public static class TelemetryHttpClientExtensions
                {
                    public static void RecordDestination(this HttpClient client, string requestUri)
                    {
                    }
                }
            }

            namespace Contoso.Orders.Api
            {
                public static class Telemetry
                {
                    public static void Record(HttpClient client)
                    {
                        client.RecordDestination($"https+http://{ResourceNames.BillingApi}");
                    }
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Delete_from_JSON_resolves_known_HTTP_destinations()
    {
        // Arrange
        const string source = """
            using System.Net.Http.Json;

            namespace Contoso.Orders.Api;

            public static class InvoicingWriter
            {
                public static Task<object?> Delete(HttpClient client)
                {
                    return client.DeleteFromJsonAsync<object>($"https+http://{ResourceNames.BillingApi}");
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Theory]
    [InlineData("Contoso.Management.Web")]
    [InlineData("Contoso.Public.Web")]
    [InlineData("Contoso.AppHost")]
    [InlineData("Contoso.Upload.BenchmarkHost")]
    [InlineData("Contoso.Orders.Tests")]
    [InlineData("Contoso.Orders.Api.Tests.Api")]
    public async Task Projects_outside_the_billing_are_excluded(string assemblyName)
    {
        // Arrange
        const string source = """
            namespace DemoProject;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    client.BaseAddress = new Uri($"https+http://{ResourceNames.BillingApi}");
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source, assemblyName);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("https+http://identity-provider")]
    [InlineData("https://identity.example.test")]
    [InlineData("https+http://model-gateway")]
    [InlineData("https+http://object-storage")]
    [InlineData("http://opentelemetry-collector:4318")]
    [InlineData("https://storage.example.test")]
    public async Task External_identity_AI_storage_and_otlp_destinations_are_excluded(string destination)
    {
        // Arrange
        var source = $$"""
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    client.BaseAddress = new Uri("{{destination}}");
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Health_telemetry_grpc_events_and_in_process_calls_are_not_ordinary_HTTP_diagnostics()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class ApprovedCommunication
            {
                public static void Configure(HealthBuilder health, TelemetryOptions telemetry, GrpcClient grpc, EventPublisher events, InvoicingModule module)
                {
                    health.AddUrlGroup(new Uri($"https+http://{ResourceNames.BillingApi}/health"));
                    telemetry.Endpoint = new Uri($"https+http://{ResourceNames.OpenTelemetryCollector}:4318");
                    grpc.Connect($"https+http://{ResourceNames.BillingApi}");
                    events.Publish(new InvoicingUpdatedIntegrationEvent());
                    module.ReadSettings();
                }
            }

            public sealed class HealthBuilder
            {
                public void AddUrlGroup(Uri uri) { }
            }

            public sealed class TelemetryOptions
            {
                public Uri? Endpoint { get; set; }
            }

            public sealed class GrpcClient
            {
                public void Connect(string address) { }
            }

            public sealed class EventPublisher
            {
                public void Publish(InvoicingUpdatedIntegrationEvent message) { }
            }

            public sealed class InvoicingUpdatedIntegrationEvent
            {
            }

            public sealed class InvoicingModule
            {
                public void ReadSettings() { }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Runtime_configured_destinations_are_not_guessed()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client, string configuredEndpoint)
                {
                    client.BaseAddress = new Uri(configuredEndpoint);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Local_aliases_reassigned_from_runtime_configuration_are_not_guessed()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client, string configuredEndpoint)
                {
                    var destination = ResourceNames.BillingApi;
                    destination = configuredEndpoint;
                    client.BaseAddress = new Uri(destination);
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Local_alias_reassignment_after_a_forbidden_use_does_not_hide_the_use()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client, string configuredEndpoint)
                {
                    var destination = ResourceNames.BillingApi;
                    client.BaseAddress = new Uri($"https+http://{destination}");
                    destination = configuredEndpoint;
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task Last_unconditional_pre_use_assignment_is_resolved()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client, string configuredEndpoint)
                {
                    var destination = configuredEndpoint;
                    destination = ResourceNames.BillingApi;
                    client.BaseAddress = new Uri($"https+http://{destination}");
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task Control_flow_assignments_remain_ambiguous()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client, string configuredEndpoint, bool useInvoicing)
                {
                    var destination = configuredEndpoint;
                    if (useInvoicing)
                    {
                        destination = ResourceNames.BillingApi;
                    }

                    client.BaseAddress = new Uri($"https+http://{destination}");
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Self_referential_local_assignment_remains_unresolved_without_analyzer_failure()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client, string configuredSuffix)
                {
                    var destination = ResourceNames.BillingApi;
                    destination = destination + configuredSuffix;
                    client.BaseAddress = new Uri($"https+http://{destination}");
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(ServiceBoundaryTestHarness.OrdersApiAssemblyName, "OrdersApi")]
    [InlineData(ServiceBoundaryTestHarness.BillingApiAssemblyName, "BillingApi")]
    public async Task Services_may_reference_their_own_resource(string assemblyName, string resourceName)
    {
        // Arrange
        var source = $$"""
            namespace ProductionApi;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    client.BaseAddress = new Uri($"https+http://{ResourceNames.{{resourceName}}}");
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source, assemblyName);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Exact_site_pragma_with_the_diagnostic_ID_and_justification_does_not_suppress_the_call()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(ServiceCollection services)
                {
            #pragma warning disable SKASPNET002 // Justification: approved synchronous exception reviewed by architecture owners.
                    services.AddHttpClient(ResourceNames.BillingApi);
            #pragma warning restore SKASPNET002
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task Generated_sources_are_excluded()
    {
        // Arrange
        const string source = """
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(HttpClient client)
                {
                    client.BaseAddress = new Uri($"https+http://{ResourceNames.BillingApi}");
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source, path: "Generated.g.cs");

        // Assert
        diagnostics.ShouldBeEmpty();
    }
}
