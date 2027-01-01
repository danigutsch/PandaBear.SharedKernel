namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests that the settings of a refreshed token are checked before any value is used.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class TokenSettingsTests
{
    [Fact]
    public async Task Valid_settings_are_read()
    {
        // Arrange
        using var home = new TemporaryHome();
        var path = await home.WriteSettings("""{"version":1,"repositories":["some-repository"],"permissions":{"contents":"write"},"tokenFile":"~/store/token"}""", TestContext.Current.CancellationToken);

        // Act
        var settings = await TokenSettings.Read(path, TestContext.Current.CancellationToken);

        // Assert
        settings.Version.ShouldBe(1);
        settings.Repositories.ShouldBe(["some-repository"]);
        settings.Permissions.ShouldHaveSingleItem().ShouldBe(new KeyValuePair<string, string>("contents", "write"));
        settings.TokenFile.ShouldBe("~/store/token");
    }

    [Theory]
    [InlineData("""{"version":2,"repositories":["a"],"permissions":{"contents":"read"},"tokenFile":"~/s/t"}""")]
    [InlineData("""{"version":1,"repositories":[],"permissions":{"contents":"read"},"tokenFile":"~/s/t"}""")]
    [InlineData("""{"version":1,"repositories":["owner/a"],"permissions":{"contents":"read"},"tokenFile":"~/s/t"}""")]
    [InlineData("""{"version":1,"repositories":["a","A"],"permissions":{"contents":"read"},"tokenFile":"~/s/t"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{},"tokenFile":"~/s/t"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":"owner"},"tokenFile":"~/s/t"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":"read"},"tokenFile":"~/s/t","other":1}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":"read"}}""")]
    [InlineData("[]")]
    public async Task Settings_outside_the_rules_are_refused(string json)
    {
        // Arrange
        using var home = new TemporaryHome();
        var path = await home.WriteSettings(json, TestContext.Current.CancellationToken);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<GitHubAppException>(
            async () => await TokenSettings.Read(path, TestContext.Current.CancellationToken));

        // Assert
        exception.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
        exception.Message.ShouldStartWith($"The token settings '{path}' are refused: ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_path_that_names_no_file_is_refused()
    {
        // Arrange
        var root = Path.GetPathRoot(Path.GetTempPath()).ShouldNotBeNull();

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<GitHubAppException>(
            async () => await TokenSettings.Read(root, TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldContain("it is not a file", StringComparison.Ordinal);
    }
}
