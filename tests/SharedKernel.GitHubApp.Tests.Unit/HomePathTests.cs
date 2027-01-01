namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests how a path that a person wrote becomes absolute.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class HomePathTests
{
    [UnixTheory]
    [InlineData("~", "/home/some")]
    [InlineData("~/store/key", "/home/some/store/key")]
    [InlineData("./~name", "/work/~name")]
    [InlineData("key", "/work/key")]
    [InlineData("/store/key", "/store/key")]
    public void A_path_starts_at_the_home_directory_or_at_the_working_directory(string value, string expected)
    {
        // Act
        var path = HomePath.Resolve(value, "/home/some/", "/work");

        // Assert
        path.ShouldBe(expected);
    }

    [UnixTheory]
    [InlineData("~other/key", "/home/some", "only ~ and ~/ name a home directory")]
    [InlineData("~/key", "", "The home directory is unknown")]
    public void A_path_without_a_known_home_directory_is_refused(string value, string home, string expected)
    {
        // Arrange
        Action resolve = () => HomePath.Resolve(value, home, "/work");

        // Act
        var exception = resolve.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
    }
}
