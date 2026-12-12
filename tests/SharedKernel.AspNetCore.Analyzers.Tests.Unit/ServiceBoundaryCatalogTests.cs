using System.Globalization;
using Microsoft.CodeAnalysis;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.AspNetCore.Analyzers.Tests.Unit;

/// <summary>Verifies how the service-boundary catalog is found, read, validated and applied to any number of services.</summary>
public sealed class ServiceBoundaryCatalogTests
{
    private const string CrossServiceCall = "client.BaseAddress = new Uri(\"https+http://billing-api\");";

    [Fact]
    public async Task A_project_without_a_catalog_reports_nothing()
    {
        // Arrange
        var source = ServiceBoundaryTestData.ConfigureSource(CrossServiceCall);

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source, catalog: null);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_additional_file_with_another_name_is_not_a_catalog()
    {
        // Arrange
        var source = ServiceBoundaryTestData.ConfigureSource(CrossServiceCall);
        var otherFile = new TestAdditionalText("ServiceBoundaries.md", ServiceBoundaryTestHarness.Catalog);

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source, [otherFile]);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("/repository/config/ServiceBoundaries.txt")]
    [InlineData("serviceboundaries.TXT")]
    public async Task A_catalog_is_found_by_its_file_name_in_any_folder_and_letter_case(string path)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var source = ServiceBoundaryTestData.ConfigureSource(CrossServiceCall);
        var catalog = new TestAdditionalText(path, ServiceBoundaryTestHarness.Catalog);

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source, [catalog]);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task Catalog_files_of_one_project_are_read_as_one_catalog()
    {
        // Arrange
        var source = ServiceBoundaryTestData.ConfigureSource(CrossServiceCall);
        var orders = new TestAdditionalText("orders/ServiceBoundaries.txt", "orders | assembly | Contoso.Orders.Api");
        var billing = new TestAdditionalText("billing/ServiceBoundaries.txt", "billing | resource | billing-api");

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source, [orders, billing]);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Theory]
    [InlineData("billing | resource", "expected service | kind | value")]
    [InlineData("billing | resource | billing-api | extra", "expected service | kind | value")]
    [InlineData("billing | resource |", "expected service | kind | value")]
    [InlineData("| resource | billing-api", "expected service | kind | value")]
    [InlineData("billing | host | billing-api", "unknown kind 'host'")]
    [InlineData("billing | Resource | billing-api", "unknown kind 'Resource'")]
    [InlineData("billing | resource | billing api", "resource 'billing api' is not a host name")]
    [InlineData("billing | resource | https://billing-api", "is not a host name")]
    [InlineData("billing | resource-constant | BillingApi", "is not a fully qualified field name")]
    [InlineData("billing | resource-constant | Contoso.Resources.1BillingApi", "is not a fully qualified field name")]
    [InlineData("billing | client-namespace | Contoso..Http", "'Contoso..Http' is not a qualified C# name")]
    [InlineData("billing | client-type | Contoso.Billing.Client<T>", "is not a qualified C# name")]
    [InlineData("orders | resource | ORDERS-API", "resource 'ORDERS-API' is declared more than once")]
    [InlineData("billing | assembly | Contoso.Orders.Api", "assembly 'Contoso.Orders.Api' is declared more than once")]
    [InlineData("billing | resource-constant | Contoso.Resources.ResourceNames.OrdersApi", "is declared more than once")]
    [InlineData("billing | client-namespace | Contoso.Orders.Contracts.Http", "is declared more than once")]
    [InlineData("orders | client-type | Contoso.Orders.IOrdersClient", "is declared more than once")]
    [InlineData("orders | name | Order service", "service 'orders' already has a name")]
    [InlineData("shipping | resource-constant | Contoso.Resources.ResourceNames.ShippingApi", "service 'shipping' needs a resource row")]
    public async Task A_row_that_cannot_be_used_is_reported_on_its_line_and_stops_the_boundary_rule(string row, string expectedMessage)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(row);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedMessage);
        const string validRows = """
            # service | kind | value
            orders | name | Orders API
            orders | assembly | Contoso.Orders.Api
            orders | resource | orders-api
            orders | resource-constant | Contoso.Resources.ResourceNames.OrdersApi
            orders | client-namespace | Contoso.Orders.Contracts.Http
            orders | client-type | Contoso.Orders.IOrdersClient
            billing | resource | billing-api

            """;
        var source = ServiceBoundaryTestData.ConfigureSource(CrossServiceCall);

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source, catalog: validRows + row);

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        var position = diagnostic.Location.GetLineSpan();
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        diagnostic.Id.ShouldBe(ServiceBoundaryTestHarness.CatalogRuleId);
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
        message.ShouldStartWith("Invalid ServiceBoundaries.txt: ", StringComparison.Ordinal);
        message.ShouldContain(expectedMessage, StringComparison.Ordinal);
        position.Path.ShouldBe(ServiceBoundaryTestHarness.CatalogPath);
        position.StartLinePosition.Line.ShouldBe(8, "the unusable row follows eight valid lines");
    }

    [Fact]
    public async Task Every_unusable_row_is_reported_in_the_file_that_holds_it()
    {
        // Arrange
        var source = ServiceBoundaryTestData.ConfigureSource(CrossServiceCall);
        var first = new TestAdditionalText("first/ServiceBoundaries.txt", "orders | assembly | Contoso.Orders.Api\nbilling | host | billing-api\nbilling");
        var second = new TestAdditionalText("second/ServiceBoundaries.txt", "orders | assembly | Contoso.Orders.Api");

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source, [first, second]);
        var places = diagnostics
            .Select(static diagnostic => diagnostic.Location.GetLineSpan())
            .Select(static position => $"{position.Path}:{position.StartLinePosition.Line}")
            .Order(StringComparer.Ordinal)
            .ToArray();
        var ids = diagnostics.Select(static diagnostic => diagnostic.Id).Distinct(StringComparer.Ordinal).ToArray();

        // Assert
        ids.ShouldBe([ServiceBoundaryTestHarness.CatalogRuleId]);
        places.ShouldBe(["first/ServiceBoundaries.txt:1", "first/ServiceBoundaries.txt:2", "second/ServiceBoundaries.txt:0"]);
    }

    [Fact]
    public async Task A_catalog_that_cannot_be_read_is_reported_instead_of_failing_the_analysis()
    {
        // Arrange
        var source = ServiceBoundaryTestData.ConfigureSource(CrossServiceCall);
        var unreadable = new UnreadableAdditionalText(ServiceBoundaryTestHarness.CatalogPath);

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source, [unreadable]);

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        diagnostic.Id.ShouldBe(ServiceBoundaryTestHarness.CatalogRuleId);
        message.ShouldContain("the catalog could not be read", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("services.AddHttpClient(\"shipping-api\");", "Shipping API ('shipping-api')")]
    [InlineData("client.BaseAddress = new Uri(\"https+http://shipping-eu\");", "Shipping API ('shipping-api')")]
    [InlineData("_ = factory.CreateClient(\"shipping-eu\");", "Shipping API ('shipping-api')")]
    [InlineData("_ = client.GetAsync(\"https://billing-api/v1\");", "Billing API ('billing-api')")]
    public async Task A_service_is_reported_for_each_other_service_of_a_catalog_with_more_than_two(string statement, string destination)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(statement);
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        const string shipping = """

            shipping | name     | Shipping API
            shipping | assembly | Contoso.Shipping.Api
            shipping | resource | shipping-api
            shipping | resource | shipping-eu
            """;
        var source = ServiceBoundaryTestData.ConfigureSource(statement);

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(
            source,
            catalog: ServiceBoundaryTestHarness.Catalog + shipping);

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        message.ShouldContain("Service 'Orders API'", StringComparison.Ordinal);
        message.ShouldContain($"service '{destination}'", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("services.AddHttpClient(\"shipping-eu\");")]
    [InlineData("client.BaseAddress = new Uri(\"https+http://shipping-api\");")]
    [InlineData("client.BaseAddress = new Uri(\"https://SHIPPING-EU/v1\");")]
    public async Task A_service_may_use_each_of_its_own_resource_names(string statement)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(statement);
        const string shipping = """

            shipping | assembly | Contoso.Shipping.Api
            shipping | assembly | Contoso.Shipping.Worker
            shipping | resource | shipping-api
            shipping | resource | shipping-eu
            """;
        var source = ServiceBoundaryTestData.ConfigureSource(statement);

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(
            source,
            assemblyName: "Contoso.Shipping.Worker",
            catalog: ServiceBoundaryTestHarness.Catalog + shipping);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_service_without_a_name_or_resource_is_shown_by_its_identifier()
    {
        // Arrange
        const string catalog = """
            orders   | assembly         | Contoso.Orders.Api
            shipping | client-namespace | Contoso.Shipping.Contracts.Http
            """;
        var source = ServiceBoundaryTestData.TypedClientSource("Contoso.Shipping.Contracts.Http");

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source, catalog: catalog);

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        message.ShouldStartWith("Service 'orders' must not call service 'shipping' over ordinary HTTP", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("client.BaseAddress = new Uri($\"https+http://{ResourceNames.BillingApi}\");", 1)]
    [InlineData("client.BaseAddress = new Uri(\"https+http://\" + ResourceNames.BillingApi + \"/v1\");", 1)]
    [InlineData("client.BaseAddress = new Uri($\"https://provider.example/{ResourceNames.BillingApi}\");", 0)]
    [InlineData("client.BaseAddress = new Uri($\"https+http://{ResourceNames.IdentityProvider}\");", 0)]
    public async Task A_resource_constant_that_is_not_a_compile_time_constant_stands_for_the_first_resource_of_its_service(
        string statement,
        int expected)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(statement);
        var support = ServiceBoundaryTestSupport.Source
            .Replace("public const string BillingApi", "public static readonly string BillingApi", StringComparison.Ordinal)
            .Replace("public const string IdentityProvider", "public static readonly string IdentityProvider", StringComparison.Ordinal);
        var source = ServiceBoundaryTestData.ConfigureSource(statement);

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source, supportSource: support);

        // Assert
        diagnostics.Count(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId).ShouldBe(expected);
    }

    [Theory]
    [InlineData("Contoso.Billing.Clients.Ledger.Reader", 1)]
    [InlineData("Contoso.Billing.Clients.Ledger.Writer", 0)]
    public async Task A_client_type_row_names_one_type_including_a_nested_one(string clientType, int expected)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(clientType);
        const string catalog = """
            orders  | assembly    | Contoso.Orders.Api
            billing | client-type | Contoso.Billing.Clients.Ledger.Reader
            """;
        var source = $$"""
            namespace Contoso.Billing.Clients
            {
                public static class Ledger
                {
                    public sealed class Reader
                    {
                    }

                    public sealed class Writer
                    {
                    }
                }
            }

            namespace Contoso.Hosting
            {
                public static class Registration
                {
                    public static void Configure(ServiceCollection services)
                    {
                        services.AddHttpClient<{{clientType}}, {{clientType}}>();
                    }
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source, catalog: catalog);

        // Assert
        diagnostics.Count(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId).ShouldBe(expected);
    }

    [Theory]
    [InlineData("services.AddHttpClient(\"billing-api\");")]
    [InlineData("services.AddHttpClient(ResourceNames.BillingApi, client => client.Timeout = TimeSpan.FromSeconds(5));")]
    [InlineData("services.AddHttpClient(\"provider\", client => client.BaseAddress = new Uri(\"https+http://billing-api\"));")]
    [InlineData("services.AddHttpClient<IInvoicingApiClient, InvoicingApiClient>();")]
    [InlineData("services.AddHttpClient<InvoicingApiClient>(client => client.Timeout = TimeSpan.FromSeconds(5));")]
    [InlineData("_ = factory.CreateClient(ResourceNames.BillingApi);")]
    [InlineData("_ = factory.CreateClient(\"provider\").GetAsync(\"https+http://billing-api/v1\");")]
    public async Task The_framework_HTTP_client_factory_registrations_and_clients_are_checked(string statement)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(statement);
        var source = $$"""
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(IServiceCollection services, IHttpClientFactory factory)
                {
                    {{statement}}
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(
            source,
            supportSource: ServiceBoundaryTestSupport.FrameworkSource);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Theory]
    [InlineData("services.AddHttpClient(\"orders-api\");")]
    [InlineData("services.AddHttpClient();")]
    [InlineData("_ = factory.CreateClient();")]
    [InlineData("_ = factory.CreateClient(\"provider\").GetAsync(\"v1/billing-api\");")]
    public async Task The_framework_HTTP_client_factory_is_not_reported_for_the_own_service_or_an_unnamed_client(string statement)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(statement);
        var source = $$"""
            namespace Contoso.Orders.Api;

            public static class Registration
            {
                public static void Configure(IServiceCollection services, IHttpClientFactory factory)
                {
                    {{statement}}
                }
            }
            """;

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(
            source,
            supportSource: ServiceBoundaryTestSupport.FrameworkSource);

        // Assert
        diagnostics.ShouldBeEmpty();
    }
}
