namespace SharedKernel.AI.Repositories.Tests.Unit;

/// <summary>Guards the path patterns that configuration files use.</summary>
public sealed class RepositoryGlobTests
{
    [Theory]
    [InlineData("src/App.cs", "src/App.cs", true)]
    [InlineData("src/App.cs", "SRC/app.CS", true)]
    [InlineData("src/App.cs", "src/App.csx", false)]
    [InlineData("src/*.cs", "src/App.cs", true)]
    [InlineData("src/*.cs", "src/.cs", true)]
    [InlineData("src/*.cs", "src/Sub/App.cs", false)]
    [InlineData("src/*", "src", false)]
    [InlineData("src/*/App.cs", "src/A/App.cs", true)]
    [InlineData("src/*/App.cs", "src/App.cs", false)]
    [InlineData("src/A?.cs", "src/Ab.cs", true)]
    [InlineData("src/A?.cs", "src/A.cs", false)]
    [InlineData("src/A?.cs", "src/A/.cs", false)]
    [InlineData("src/**", "src/App.cs", true)]
    [InlineData("src/**", "src/A/B/App.cs", true)]
    [InlineData("src/**", "src", false)]
    [InlineData("src/**", "srcs/App.cs", false)]
    [InlineData("**/App.cs", "App.cs", true)]
    [InlineData("**/App.cs", "a/b/App.cs", true)]
    [InlineData("**/App.cs", "a/b/MyApp.cs", false)]
    [InlineData("src/**/Auth/**", "src/Auth/Login.cs", true)]
    [InlineData("src/**/Auth/**", "src/a/b/Auth/c/Login.cs", true)]
    [InlineData("src/**/Auth/**", "src/a/Auth", false)]
    [InlineData("**", "anything/at/all", true)]
    [InlineData("*a*b*", "xxaxxbxx", true)]
    [InlineData("*a*b*", "xxbxxaxx", false)]
    [InlineData("**/*Token*.cs", "src/RefreshTokenStore.cs", true)]
    public void A_pattern_matches_whole_paths_without_case(string pattern, string path, bool expected)
    {
        // Act
        var isMatch = RepositoryGlob.IsMatch(pattern, path);

        // Assert
        isMatch.ShouldBe(expected);
    }

    [Theory]
    [InlineData("src/**", true)]
    [InlineData("**", true)]
    [InlineData("*.cs", true)]
    [InlineData("", false)]
    [InlineData(" ", false)]
    [InlineData(null, false)]
    [InlineData("/src", false)]
    [InlineData("src/", false)]
    [InlineData("src//a", false)]
    [InlineData("src/./a", false)]
    [InlineData("src/../a", false)]
    [InlineData("src\\a", false)]
    [InlineData("c:/a", false)]
    [InlineData("src/a**", false)]
    [InlineData("src/**a", false)]
    [InlineData("src/***", false)]
    [InlineData("src/a\u0000", false)]
    public void A_pattern_is_valid_only_as_a_relative_path_with_wildcards(string? pattern, bool expected)
    {
        // Act
        var isValid = RepositoryGlob.IsValid(pattern);

        // Assert
        isValid.ShouldBe(expected);
    }

    [Fact]
    public void An_invalid_pattern_matches_nothing_and_says_so()
    {
        // Act
        Action match = () => RepositoryGlob.IsMatch("src/a**", "src/ab");

        // Assert
        match.ShouldThrow<ArgumentException>().ParamName.ShouldBe("pattern");
    }

    [Fact]
    public void An_unclear_path_gets_no_answer()
    {
        // Act
        Action match = () => RepositoryGlob.IsMatch("src/**", "src/../a");

        // Assert
        match.ShouldThrow<ArgumentException>().ParamName.ShouldBe("path");
    }

    [Fact]
    public void A_long_run_of_wildcards_is_matched_without_trying_every_split()
    {
        // Arrange
        var pattern = string.Concat(Enumerable.Repeat("*a", 40)) + "b";
        var path = new string('a', 4000);

        // Act
        var isMatch = RepositoryGlob.IsMatch(pattern, path);

        // Assert
        isMatch.ShouldBeFalse();
    }
}
