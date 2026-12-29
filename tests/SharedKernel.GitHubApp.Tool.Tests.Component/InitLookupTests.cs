namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests how <c>init</c> finds the ids that are not given.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class InitLookupTests
{
    [Theory]
    [InlineData("--app-id", "11")]
    [InlineData("--client-id", "Iv23example")]
    public async Task One_identifier_of_the_app_is_enough(string option, string value)
    {
        // Arrange
        using var tool = new ToolHarness();

        // Act
        var result = await tool.Run("init", "--directory", tool.Credentials, option, value, "--private-key", tool.WriteKey(), "--force");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldContain("use App 11, installation 22\n", StringComparison.Ordinal);
        using var identity = new CredentialFiles(tool.Credentials).Load();
        identity.Credentials.ShouldBe(new AppCredentials(11, 22));
    }

    [Fact]
    public async Task A_client_ID_with_a_named_installation_asks_for_the_app_ID()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.GitHub.InstallationsAnswer = """[{"id":22,"app_id":11},{"id":33,"app_id":11}]""";

        // Act
        var result = await tool.Run("init", "--directory", tool.Credentials, "--client-id", "Iv23example", "--installation-id", "33", "--private-key", tool.WriteKey());

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldContain("use App 11, installation 33\n", StringComparison.Ordinal);
        Directory.Exists(tool.Credentials).ShouldBeFalse();
    }

    [Fact]
    public async Task Both_numeric_IDs_need_no_request()
    {
        // Arrange
        using var tool = new ToolHarness();

        // Act
        var result = await tool.Run("init", "--directory", tool.Credentials, "--app-id", "11", "--installation-id", "22", "--private-key", tool.WriteKey());

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Several_installations_write_nothing()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.GitHub.InstallationsAnswer = """[{"id":22,"app_id":11},{"id":33,"app_id":11}]""";

        // Act
        var result = await tool.Run("init", "--directory", tool.Credentials, "--app-id", "11", "--private-key", tool.WriteKey(), "--force");

        // Assert
        result.ExitCode.ShouldBe(78);
        result.Error.ShouldContain("22, 33", StringComparison.Ordinal);
        Directory.Exists(tool.Credentials).ShouldBeFalse();
    }

    [Theory]
    [InlineData]
    [InlineData("--app-id", "11", "--client-id", "Iv23example")]
    public async Task Exactly_one_identifier_of_the_app_is_needed(params string[] identifiers)
    {
        // Arrange
        using var tool = new ToolHarness();

        // Act
        var result = await tool.Run(["init", "--directory", tool.Credentials, "--private-key", tool.WriteKey(), .. identifiers]);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("Give either --app-id or --client-id.", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }
}
