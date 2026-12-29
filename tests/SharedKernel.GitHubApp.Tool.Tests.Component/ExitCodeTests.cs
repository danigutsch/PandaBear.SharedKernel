using System.Net;
using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests that each kind of failure has its own exit code, so a scheduler can tell one that repeats from one that may pass.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class ExitCodeTests
{
    [Theory]
    [InlineData("--permissions", "contents=read")]
    [InlineData("--permissions", "contents", "--all-repositories")]
    [InlineData("--permissions", "contents=read", "--all-repositories", "--output", " ")]
    [InlineData("--all-repositories")]
    public async Task Token_exits_78_for_input_that_the_tool_rejects(params string[] arguments)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var result = await tool.Run(["token", "--directory", tool.Credentials, .. arguments]);

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Token_exits_66_for_missing_and_for_malformed_credentials()
    {
        // Arrange
        using var tool = new ToolHarness();
        var missing = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--all-repositories");
        tool.Install();
        await File.WriteAllTextAsync(Path.Combine(tool.Credentials, "github-app.pem"), "garbage", TestContext.Current.CancellationToken);

        // Act
        var malformed = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--all-repositories");

        // Assert
        missing.ExitCode.ShouldBe(66, missing.Error);
        malformed.ExitCode.ShouldBe(66, malformed.Error);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [AccessDenialFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Token_exits_66_for_credential_files_that_cannot_be_opened()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        var key = Path.Combine(tool.Credentials, "github-app.pem");
        File.SetUnixFileMode(key, UnixFileMode.None);
        var lockedKey = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--all-repositories");
        File.SetUnixFileMode(key, UnixFileMode.UserRead);
        File.SetUnixFileMode(Path.Combine(tool.Credentials, "github-app.json"), UnixFileMode.None);

        // Act
        var lockedSettings = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--all-repositories");

        // Assert
        lockedKey.ExitCode.ShouldBe(66, lockedKey.Error);
        lockedSettings.ExitCode.ShouldBe(66, lockedSettings.Error);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Token_exits_2_for_an_answer_with_a_blank_token()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        tool.GitHub.TokenBody = """{"token":"  "}""";

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--all-repositories", "--output", "token");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        tool.InWork("token").ShouldNotExistAsFile();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, 77)]
    [InlineData(HttpStatusCode.Forbidden, 77)]
    [InlineData(HttpStatusCode.NotFound, 77)]
    [InlineData(HttpStatusCode.UnprocessableEntity, 77)]
    [InlineData(HttpStatusCode.RequestTimeout, 75)]
    [InlineData(HttpStatusCode.TooManyRequests, 75)]
    [InlineData(HttpStatusCode.InternalServerError, 75)]
    [InlineData(HttpStatusCode.ServiceUnavailable, 75)]
    public async Task Token_exits_77_for_a_refusal_and_75_for_an_answer_that_may_change(HttpStatusCode status, int expected)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        tool.GitHub.TokenStatus = status;

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--all-repositories");

        // Assert
        result.ExitCode.ShouldBe(expected, result.Error);
        result.Error.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Token_exits_75_when_the_service_is_not_reached()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        tool.GitHub.Unreachable = true;

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--all-repositories");

        // Assert
        result.ExitCode.ShouldBe(75, result.Error);
        result.Error.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Token_exits_2_for_an_answer_without_a_token()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        tool.GitHub.TokenBody = "{}";

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--all-repositories");

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
    }

    [Fact]
    public async Task A_command_line_that_does_not_parse_exits_1()
    {
        // Arrange
        using var tool = new ToolHarness();

        // Act
        var result = await tool.Run("token", "--unknown");

        // Assert
        result.ExitCode.ShouldBe(1, result.Error);
    }

    [Theory]
    [InlineData(false, false, HttpStatusCode.NotFound, 77)]
    [InlineData(true, false, HttpStatusCode.Unauthorized, 77)]
    [InlineData(true, false, HttpStatusCode.BadGateway, 75)]
    [InlineData(true, true, null, 75)]
    [UnsupportedOSPlatform("windows")]
    public async Task Publish_exits_77_for_a_refusal_and_75_when_the_service_is_not_reached(bool withTokenFile, bool unreachable, HttpStatusCode? refusal, int expected)
    {
        // Arrange
        using var scenario = await PublishScenario.Create();
        scenario.Tool.GitHub.Refusal = refusal;
        scenario.Tool.GitHub.Unreachable = unreachable;

        // Act
        var result = await scenario.Publish(withTokenFile);

        // Assert
        result.ExitCode.ShouldBe(expected, result.Error);
        result.Error.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Publish_exits_66_for_an_unusable_token_file_and_78_for_a_token_file_with_a_directory()
    {
        // Arrange
        using var scenario = await PublishScenario.Create();
        File.SetUnixFileMode(scenario.TokenFile, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);

        // Act
        var unusable = await scenario.Publish(withTokenFile: true);
        var both = await scenario.Publish(withTokenFile: true, "--directory", scenario.Tool.Credentials);

        // Assert
        unusable.ExitCode.ShouldBe(66, unusable.Error);
        both.ExitCode.ShouldBe(78, both.Error);
        scenario.Tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "private key")]
    [InlineData(HttpStatusCode.Forbidden, "permission")]
    [InlineData(HttpStatusCode.NotFound, "installation id")]
    [InlineData(HttpStatusCode.UnprocessableEntity, "outside the installation")]
    [InlineData(HttpStatusCode.BadGateway, "later run")]
    public async Task A_refused_mint_says_what_that_status_usually_means(HttpStatusCode status, string expected)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        tool.GitHub.TokenStatus = status;

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--all-repositories");

        // Assert
        result.Error.ShouldContain($"HTTP {(int)status}", StringComparison.Ordinal);
        result.Error.ShouldContain("hint: ", StringComparison.Ordinal);
        result.Error.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_publish_that_a_token_file_may_not_do_names_the_permission_and_not_an_expiry_or_the_base_commit()
    {
        // Arrange
        using var scenario = await PublishScenario.Create();
        scenario.Tool.GitHub.RefStatus = HttpStatusCode.Forbidden;

        // Act
        var result = await scenario.Publish(withTokenFile: true);

        // Assert
        result.ExitCode.ShouldBe(77, result.Error);
        result.Error.ShouldContain("HTTP 403", StringComparison.Ordinal);
        result.Error.ShouldContain("contents=write", StringComparison.Ordinal);
        result.Error.ShouldContain(scenario.TokenFile, StringComparison.Ordinal);
        result.Error.ShouldNotContain("expired", StringComparison.Ordinal);
        result.Error.ShouldNotContain("base commit must exist", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(66)]
    [InlineData(75)]
    [InlineData(77)]
    [InlineData(78)]
    public void The_readme_documents_each_exit_code(int code)
    {
        // Arrange
        var readme = DocumentedCommandLines.ReadToolReadme();

        // Act
        var documented = readme.Contains($"| {code} |", StringComparison.Ordinal);

        // Assert
        documented.ShouldBeTrue($"the exit code table of the README must have a row for {code}");
    }
}
