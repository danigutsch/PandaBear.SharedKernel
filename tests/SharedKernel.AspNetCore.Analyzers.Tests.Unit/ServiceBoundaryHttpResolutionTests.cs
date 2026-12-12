using System.Globalization;

namespace SharedKernel.AspNetCore.Analyzers.Tests.Unit;

/// <summary>Verifies static resolution of URIs, client names and locals, and that undecided values are not guessed.</summary>
public sealed class ServiceBoundaryHttpResolutionTests
{
    private const string BillingBase = "new Uri(\"https+http://billing-api\")";
    private const string BillingRequest = "var request = new HttpRequestMessage(HttpMethod.Get, \"https+http://billing-api/v1\"); ";

    [Fact]
    public void Initialize_requires_a_context()
    {
        // Arrange
        var analyzer = new ServiceBoundaryHttpAnalyzer();

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>(() => analyzer.Initialize(null!));

        // Assert
        exception.ParamName.ShouldBe("context");
    }

    [Theory]
    [InlineData("client.BaseAddress = true ? " + BillingBase + " : runtimeUri;")]
    [InlineData("client.BaseAddress = flag ? " + BillingBase + " : runtimeUri;")]
    [InlineData("client.BaseAddress = " + BillingBase + " + new RelativeEndpoint();")]
    [InlineData("var host = \"billing-api\"; var attempts = 0; attempts++; client.BaseAddress = new Uri($\"https+http://{host}\");")]
    [InlineData("var host = \"billing-api\"; _ = int.TryParse(configured, out var port); client.BaseAddress = new Uri($\"https+http://{host}\");")]
    [InlineData("client.BaseAddress = new Uri(new Uri(\"https://provider.example\"), \"https+http://billing-api/v1\");")]
    [InlineData("string? value; if (flag) { value = configured; } else { value = null; } client.BaseAddress = new Uri(value ?? \"https+http://billing-api\");")]
    [InlineData("services.AddHttpClient(\"provider\", configure => { configure.Timeout = TimeSpan.FromSeconds(5); configure.BaseAddress = " + BillingBase + "; });")]
    public async Task Statically_known_base_addresses_remain_destinations(string statements)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(statements);
        var source = ServiceBoundaryTestData.ConfigureSource(statements);

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Theory]
    [InlineData("client.BaseAddress = false ? " + BillingBase + " : runtimeUri;")]
    [InlineData("client.BaseAddress = flag ? new Uri(\"https+http://orders-api\") : runtimeUri;")]
    [InlineData("var host = \"billing-api\"; System.Threading.Volatile.Write(ref host, configured); client.BaseAddress = new Uri($\"https+http://{host}\");")]
    [InlineData("client.BaseAddress = new Uri($\"https+http://{ResourceNames.BillingApi,11}\");")]
    [InlineData("var settings = new EndpointSettings(); settings.BaseAddress = " + BillingBase + ";")]
    public async Task Unreachable_own_or_runtime_base_addresses_are_not_destinations(string statements)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(statements);
        var source = ServiceBoundaryTestData.ConfigureSource(statements);

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("var suffix = \"-api\"; services.AddHttpClient(\"billing\" + suffix);")]
    [InlineData("var suffix = \"api\"; _ = factory.CreateClient($\"billing-{suffix}\");")]
    [InlineData("services.AddHttpClient(\"billing-\" + (string)(object)\"api\");")]
    public async Task Composed_named_clients_resolve_static_components_to_an_exact_resource_name(string statements)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(statements);
        var source = ServiceBoundaryTestData.ConfigureSource(statements);

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Theory]
    [InlineData("services.AddHttpClient(configured + \"-api\");")]
    [InlineData("services.AddHttpClient(\"billing-\" + configured);")]
    [InlineData("services.AddHttpClient(\"billing-api\" + string.Empty);")]
    [InlineData("services.AddHttpClient(string.Empty);")]
    [InlineData("services.AddHttpClient(ResourceNames.IdentityProvider);")]
    [InlineData("var shard = 1; services.AddHttpClient($\"billing-api{shard + 1}\");")]
    [InlineData("var name = \"billing\"; name = name + \"-api\"; services.AddHttpClient(name);")]
    [InlineData("string name; if (flag) { name = \"provider\"; } else { name = \"billing-api\"; } _ = factory.CreateClient($\"{name}\");")]
    public async Task Named_clients_with_runtime_or_unrelated_components_are_not_guessed(string statements)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(statements);
        var source = ServiceBoundaryTestData.ConfigureSource(statements);

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("(string)(object)\"v1\"")]
    [InlineData("new Uri(\"v1\", UriKind.RelativeOrAbsolute)")]
    public async Task Two_argument_URI_statically_relative_components_keep_the_internal_base_destination(string relativeComponent)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(relativeComponent);
        var source = ServiceBoundaryTestData.ConfigureSource(
            $"client.BaseAddress = new Uri({BillingBase}, {relativeComponent});");

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Theory]
    [InlineData("new RoutePath()")]
    [InlineData("(object)configured as string")]
    [InlineData("\"http://[\"")]
    [InlineData("new Uri(new Uri(\"https://provider.example\"), \"v1\")")]
    [InlineData("new Uri(\"https://provider.example/v1\")")]
    [InlineData("new Uri(\"https://provider.example/v1\", UriKind.Absolute)")]
    [InlineData("new Uri(\"v1\", UriKind.Absolute)")]
    [InlineData("new Uri(\"v1\", kind)")]
    [InlineData("new Uri(\"v1\", new UriCreationOptions())")]
    public async Task Two_argument_URI_components_that_are_not_statically_relative_are_not_guessed(string relativeComponent)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(relativeComponent);
        var source = ServiceBoundaryTestData.ConfigureSource(
            $"client.BaseAddress = new Uri({BillingBase}, {relativeComponent});");

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("string path; if (flag) { path = \"v1\"; } else { path = \"v2\"; } client.BaseAddress = new Uri(" + BillingBase + ", path);")]
    [InlineData("var relative = new Uri(\"v1\", UriKind.Relative); relative = new Uri(" + BillingBase + ", relative); client.BaseAddress = relative;")]
    public async Task Two_argument_URI_ambiguous_or_self_referential_local_components_remain_unresolved(string statements)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(statements);
        var source = ServiceBoundaryTestData.ConfigureSource(statements);

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("var first = otherRequest; var second = first; first = second; first.RequestUri = runtimeUri;")]
    [InlineData("HttpRequestMessage alias; if (flag) { alias = request; } else { alias = otherRequest; } alias.RequestUri = runtimeUri;")]
    public async Task Request_URI_mutation_through_a_local_that_is_not_a_definite_alias_preserves_the_destination(string mutation)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(mutation);
        var source = ServiceBoundaryTestData.ConfigureSource(
            $"{BillingRequest}{mutation} _ = client.SendAsync(request);");

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Fact]
    public async Task Runtime_request_URI_mutation_through_a_converted_request_reference_invalidates_the_original_destination()
    {
        // Arrange
        var source = ServiceBoundaryTestData.ConfigureSource(
            $"{BillingRequest}((HttpRequestMessage)(object)request).RequestUri = runtimeUri; _ = client.SendAsync(request);");

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("object boxed = request; ((HttpRequestMessage)boxed).RequestUri = runtimeUri;")]
    [InlineData("var alias = request; object boxed = alias; ((HttpRequestMessage)boxed).RequestUri = runtimeUri;")]
    [InlineData("var alias = request; alias.RequestUri = runtimeUri;")]
    public async Task Runtime_request_URI_mutation_through_a_definite_alias_invalidates_the_original_destination(string mutation)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(mutation);
        var source = ServiceBoundaryTestData.ConfigureSource(
            $"{BillingRequest}{mutation} _ = client.SendAsync(request);");

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("new HttpRequestMessage { Method = HttpMethod.Post, RequestUri = new Uri(\"https+http://billing-api/v1\") }")]
    [InlineData("new HttpRequestMessage(HttpMethod.Get, \"https+http://billing-api/v1\") { Version = new Version(2, 0) }")]
    public async Task Request_initializers_that_set_other_properties_keep_the_known_destination(string request)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(request);
        var source = ServiceBoundaryTestData.ConfigureSource($"_ = client.SendAsync({request});");

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Theory]
    [InlineData("_ = client.GetFromJsonAsync<object>(\"https+http://billing-api/v1\");")]
    [InlineData("_ = client.GetFromJsonAsAsyncEnumerable<object>(\"https+http://billing-api/v1\");")]
    [InlineData("_ = client.PostAsJsonAsync(\"https+http://billing-api/v1\", configured);")]
    [InlineData("_ = client.PutAsJsonAsync(\"https+http://billing-api/v1\", configured);")]
    [InlineData("_ = client.PatchAsJsonAsync(\"https+http://billing-api/v1\", configured);")]
    public async Task JSON_request_extensions_resolve_known_HTTP_destinations(string statements)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(statements);
        var source = ServiceBoundaryTestData.ConfigureSource(statements);

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Theory]
    [InlineData("services.AddHttpClient(\"orders-api\");")]
    [InlineData("var destination = flag ? ResourceNames.BillingApi : ResourceNames.OrdersApi; client.BaseAddress = new Uri($\"https+http://{destination}\");")]
    public async Task Billing_to_orders_calls_report_the_billing_source_and_the_orders_destination(string statements)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(statements);
        var source = ServiceBoundaryTestData.ConfigureSource(statements);

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source, ServiceBoundaryTestHarness.BillingApiAssemblyName);

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        message.ShouldContain("Service 'Billing API'", StringComparison.Ordinal);
        message.ShouldContain("Orders API ('orders-api')", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ServiceBoundaryTestHarness.BillingApiAssemblyName, "Contoso.Orders.Contracts.Http")]
    [InlineData(ServiceBoundaryTestHarness.BillingApiAssemblyName, "Contoso.Orders.Contracts.Http.Tours")]
    [InlineData(ServiceBoundaryTestHarness.OrdersApiAssemblyName, "Contoso.Billing.Contracts.Http")]
    [InlineData(ServiceBoundaryTestHarness.OrdersApiAssemblyName, "Contoso.Billing.Contracts.Http.Tours")]
    [InlineData(ServiceBoundaryTestHarness.OrdersApiAssemblyName, "Contoso.Invoicing.Contracts.Http.Management")]
    public async Task Typed_clients_from_another_API_contract_namespace_are_destinations(string assemblyName, string contractNamespace)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(assemblyName);
        ArgumentException.ThrowIfNullOrWhiteSpace(contractNamespace);
        var source = ServiceBoundaryTestData.TypedClientSource(contractNamespace);

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source, assemblyName);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Theory]
    [InlineData(ServiceBoundaryTestHarness.OrdersApiAssemblyName, "Contoso.Orders.Contracts.Http")]
    [InlineData(ServiceBoundaryTestHarness.BillingApiAssemblyName, "Contoso.Billing.Contracts.Http")]
    [InlineData(ServiceBoundaryTestHarness.OrdersApiAssemblyName, "Contoso.Billing.Contracts.HttpClients")]
    public async Task Typed_clients_from_the_own_or_an_unrelated_contract_namespace_are_not_destinations(string assemblyName, string contractNamespace)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(assemblyName);
        ArgumentException.ThrowIfNullOrWhiteSpace(contractNamespace);
        var source = ServiceBoundaryTestData.TypedClientSource(contractNamespace);

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source, assemblyName);

        // Assert
        diagnostics.ShouldBeEmpty();
    }
}
