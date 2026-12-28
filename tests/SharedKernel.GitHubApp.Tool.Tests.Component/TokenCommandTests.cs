using System.Net;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests the <c>token</c> command.</summary>
/// <summary>Tests and helpers of the GitHub App library.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class TokenCommandTests
{
    [Fact]
    public async Task The_token_goes_to_standard_output_only()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=write,metadata=read", "--repository", "r");

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldBe(FakeGitHub.Secret + Environment.NewLine);
        result.Error.ShouldBeEmpty();
        tool.GitHub.Handler.Requests.ShouldHaveSingleItem().PathAndQuery.ShouldBe("/app/installations/22/access_tokens");
    }

    [Fact]
    public async Task A_refusal_names_the_status_code_and_not_the_answer()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        tool.GitHub.TokenStatus = HttpStatusCode.Unauthorized;
        tool.GitHub.TokenBody = $$"""{"message":"bad {{FakeGitHub.Secret}}"}""";

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--all-repositories");

        // Assert
        result.ExitCode.ShouldBe(77);
        result.Output.ShouldBeEmpty();
        result.Error.ShouldContain("HTTP 401", StringComparison.Ordinal);
        result.Error.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_credentials_and_a_malformed_key_are_clear_errors()
    {
        // Arrange
        using var tool = new ToolHarness();
        var missing = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--all-repositories");
        tool.Install();
        await File.WriteAllTextAsync(Path.Combine(tool.Credentials, "github-app.pem"), "garbage", TestContext.Current.CancellationToken);

        // Act
        var malformed = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--all-repositories");

        // Assert
        missing.ExitCode.ShouldBe(66);
        missing.Error.ShouldContain("does not exist", StringComparison.Ordinal);
        malformed.ExitCode.ShouldBe(66);
        malformed.Error.ShouldContain("RSA private key", StringComparison.Ordinal);
        malformed.Error.ShouldNotContain("garbage", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Bad_permissions_fail_before_any_request()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents", "--all-repositories");

        // Assert
        result.ExitCode.ShouldBe(78);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_token_reaches_only_the_named_repositories()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--repository", "a", "--repository", "b");

        // Assert
        result.ExitCode.ShouldBe(0);
        tool.GitHub.Calls(HttpMethod.Post, "/app/installations/").ShouldHaveSingleItem().Body.ShouldContain("\"repositories\":[\"a\",\"b\"]", StringComparison.Ordinal);
    }

    [Fact]
    public async Task All_repositories_sends_no_repository_list()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--all-repositories");

        // Assert
        result.ExitCode.ShouldBe(0);
        tool.GitHub.Calls(HttpMethod.Post, "/app/installations/").ShouldHaveSingleItem().Body.ShouldNotContain("repositories", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData]
    [InlineData("--repository", "a", "--all-repositories")]
    public async Task Naming_no_scope_or_two_scopes_fails_before_any_request(params string[] scope)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var result = await tool.Run(["token", "--directory", tool.Credentials, "--permissions", "contents=read", .. scope]);

        // Assert
        result.ExitCode.ShouldBe(78);
        result.Error.ShouldContain("--all-repositories", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }
}
