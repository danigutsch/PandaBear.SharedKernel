namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests that an environment that selects how git signs is refused.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class SigningSelectionTests
{
    [Theory]
    [InlineData("GIT_CONFIG_COUNT")]
    [InlineData("GIT_CONFIG_PARAMETERS")]
    [InlineData("GIT_CONFIG_GLOBAL")]
    [InlineData("GIT_CONFIG_SYSTEM")]
    [InlineData("GIT_COMMITTER_NAME")]
    [InlineData("GIT_COMMITTER_EMAIL")]
    public void A_variable_that_can_select_the_key_is_named_without_its_value(string variable)
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<GitHubAppException>(() => SigningSelection.Refuse(name => name == variable ? "private-detail" : null));

        // Assert
        exception.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
        exception.Message.ShouldContain(variable, StringComparison.Ordinal);
        exception.Message.ShouldNotContain("private-detail", StringComparison.Ordinal);
    }

    [Fact]
    public void An_environment_without_such_a_variable_is_accepted()
    {
        // Act
        var refusal = Record.Exception(static () => SigningSelection.Refuse(static name => name == "GIT_CONFIG_COUNT" ? string.Empty : null));

        // Assert
        refusal.ShouldBeNull();
    }
}
