namespace SharedKernel.AspNetCore.Analyzers.Tests.Unit;

/// <summary>Verifies destinations found behind request initializers and resource names that are not compile-time constants.</summary>
public sealed class ServiceBoundaryHttpRequestShapeTests
{
    [Theory]
    [InlineData("Method = HttpMethod.Get, RequestUri = new Uri(\"https+http://billing-api/v1\")")]
    [InlineData("Headers = { { \"X-Trace\", \"1\" } }, RequestUri = new Uri(\"https+http://billing-api/v1\")")]
    [InlineData("RequestUri = new Uri(\"https+http://billing-api/v1\"), Method = HttpMethod.Get")]
    public async Task Send_finds_the_request_destination_among_other_initialized_members(string members)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(members);
        var source = ServiceBoundaryTestData.ConfigureSource(
            $"var request = new HttpRequestMessage {{ {members} }}; _ = client.SendAsync(request);");

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }

    [Theory]
    [InlineData("Method = HttpMethod.Get")]
    [InlineData("Headers = { { \"X-Trace\", \"1\" } }")]
    public async Task Send_ignores_a_request_whose_initializer_sets_no_destination(string members)
    {
        // Arrange
        ArgumentException.ThrowIfNullOrWhiteSpace(members);
        var source = ServiceBoundaryTestData.ConfigureSource(
            $"var request = new HttpRequestMessage {{ {members} }}; _ = client.SendAsync(request);");

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("services.AddHttpClient($\"{ResourceNames.BillingApi}\");", 1)]
    [InlineData("services.AddHttpClient(\"\" + ResourceNames.BillingApi);", 1)]
    [InlineData("services.AddHttpClient($\"{ResourceNames.BillingApi}-backup\");", 0)]
    [InlineData("services.AddHttpClient($\"{ResourceNames.IdentityProvider}\");", 0)]
    public async Task Composed_named_clients_recognise_a_repository_resource_name_that_is_not_a_constant(string statement, int expected)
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

    [Fact]
    public async Task A_fallback_destination_behind_a_runtime_field_is_still_checked()
    {
        // Arrange
        var source = ServiceBoundaryTestData.ConfigureSource(
            "client.BaseAddress = new Uri(string.Empty ?? \"https+http://billing-api\");");

        // Act
        var diagnostics = await ServiceBoundaryTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem(static candidate => candidate.Id == ServiceBoundaryTestHarness.HttpRuleId);
    }
}
