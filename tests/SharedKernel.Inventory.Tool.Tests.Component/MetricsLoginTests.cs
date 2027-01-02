namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the agent usage commands sign in to a store behind a login, and never send or print a password they should not.</summary>
public sealed class MetricsLoginTests
{
    private const string Variable = "FIXTURE_METRICS_LOGIN_PASSWORD";
    private const string Password = "fixture-login-pass";
    private const string Expected = "Basic cmVwb3J0ZXI6Zml4dHVyZS1sb2dpbi1wYXNz";
    private const string Login = "login: { username: reporter, passwordRef: " + Variable + " }";
    private const string Line = """{"harness":"hermes","provider":"anthropic","model":"model-a","input":1,"output":2}""" + "\n";
    private const string Secure = "otlpUrl: https://metrics.example.test/opentelemetry/v1/metrics\nledger: usage\nversion: 1\n";

    [Fact]
    public async Task An_export_signs_in_to_an_address_behind_a_login()
    {
        // Arrange
        using var scope = new EnvironmentScope(Variable);
        scope.SetAll(Password);
        using var f = new AgentUsageExportFixture();
        f.Append(Line);

        // Act
        var result = await f.Run(Secure + Login);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceedQuietly();
        f.Logins.ShouldHaveSingleItem().ShouldBe(Expected);
    }

    [Fact]
    public async Task A_report_signs_in_for_every_question()
    {
        // Arrange
        using var scope = new EnvironmentScope(Variable);
        scope.SetAll(Password);
        using var f = new AgentUsageFixture();

        // Act
        var result = await f.Run([], "metricsUrl: http://metrics.example.test:8428", "metricsUrl: https://metrics.example.test\n" + Login);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceedQuietly();
        f.Logins.ShouldNotBeEmpty();
        f.Logins.ShouldAllSatisfy(static login => login.ShouldBe(Expected));
    }

    [Theory]
    [InlineData("")]
    [InlineData("CHANGE_ME")]
    public async Task An_export_without_the_password_sends_nothing_and_keeps_the_totals(string value)
    {
        // Arrange
        using var scope = new EnvironmentScope(Variable);
        scope.SetAll(value);
        using var f = new AgentUsageExportFixture();
        f.Append(Line);

        // Act
        var result = await f.Run(Secure + Login);

        // Assert
        result.ShouldFail(2, $"UNPROVEN: the metrics store was not asked: the variable {Variable} is not set or is a placeholder.");
        f.Requests.ShouldBeEmpty();
        f.TotalsPath.ShouldExistAsFile("the next run sends the saved totals");
    }

    [Fact]
    public async Task A_report_without_the_password_asks_nothing()
    {
        // Arrange
        using var scope = new EnvironmentScope(Variable);
        scope.SetAll("");
        using var f = new AgentUsageFixture();

        // Act
        var result = await f.Run([], "metricsUrl: http://metrics.example.test:8428", "metricsUrl: https://metrics.example.test\n" + Login);

        // Assert
        result.ShouldFail(2, $"UNPROVEN: the metrics store was not asked: the variable {Variable} is not set or is a placeholder.");
        f.Queries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("https://metrics", "http://metrics")]
    [InlineData("username: reporter", "username: \"re:porter\"")]
    [InlineData("username: reporter, ", "")]
    [InlineData("passwordRef: " + Variable, "password: value")]
    [InlineData("passwordRef: " + Variable, "passwordRef: \"NAME=value\"")]
    public async Task A_login_that_is_malformed_or_would_travel_unencrypted_is_refused(string from, string to)
    {
        // Arrange
        using var scope = new EnvironmentScope(Variable);
        scope.SetAll(Password);
        using var f = new AgentUsageExportFixture();
        f.Append(Line);

        // Act
        var result = await f.Run((Secure + Login).Replace(from, to, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        f.Requests.ShouldBeEmpty();
        f.TotalsPath.ShouldNotExistAsFile("a refused declaration must not move the totals");
    }
}
