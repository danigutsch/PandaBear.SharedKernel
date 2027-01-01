using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests where a refreshed token file may be, and the proof of a written one.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class TokenFilePathTests
{
    private const string Token = "ghs_new";

    [UnixTheory]
    [InlineData("~/store/token")]
    [InlineData("/home/some/store/token")]
    public void A_token_file_in_its_own_directory_below_the_home_directory_is_accepted(string tokenFile)
    {
        // Act
        var path = TokenFilePath.Resolve(tokenFile, "/home/some/", ["/home/some/hidden"]);

        // Assert
        path.ShouldBe("/home/some/store/token");
    }

    [UnixTheory]
    [InlineData("store/token", "must be an absolute file path")]
    [InlineData("~/store/../token", "must be an absolute file path")]
    [InlineData("~/store/", "must be an absolute file path")]
    [InlineData("~/token", "must be in its own directory")]
    [InlineData("/tmp/store/token", "must be in its own directory")]
    [InlineData("~/hidden/token", "must not be under")]
    [InlineData("~/outer/token", "must not be under")]
    public void A_token_file_in_another_place_is_refused(string tokenFile, string expected)
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<GitHubAppException>(() => TokenFilePath.Resolve(tokenFile, "/home/some", ["/home/some/hidden", "/home/some/outer/inner"]));

        // Assert
        exception.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
    }

    [UnixFact]
    public void A_missing_directory_is_created_for_the_owner_alone()
    {
        // Arrange
        using var home = new TemporaryDirectory();
        var path = Path.Combine(home.Path, "store", "token");

        // Act
        TokenFilePath.Prepare(path, home.Path);

        // Assert
        var mode = TokenFilePath.Octal(File.GetUnixFileMode(Path.GetDirectoryName(path)!));
        mode.ShouldBe("0700");
    }

    [UnixFact]
    public void A_directory_that_lets_the_group_in_is_refused()
    {
        // Arrange
        using var home = new TemporaryDirectory();
        var store = Directory.CreateDirectory(Path.Combine(home.Path, "store")).FullName;
        File.SetUnixFileMode(store, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead);

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<GitHubAppException>(() => TokenFilePath.Prepare(Path.Combine(store, "token"), home.Path));

        // Assert
        exception.Message.ShouldContain("its directory has mode 0740", StringComparison.Ordinal);
    }

    [UnixFact]
    public void A_directory_in_place_of_the_token_file_is_refused()
    {
        // Arrange
        using var home = new TemporaryDirectory();
        var path = Directory.CreateDirectory(Path.Combine(home.Path, "store", "token")).FullName;

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<GitHubAppException>(() => TokenFilePath.Prepare(path, home.Path));

        // Assert
        exception.Message.ShouldContain("it is a directory", StringComparison.Ordinal);
    }

    [UnixFact]
    public void A_written_owner_only_token_file_is_proven()
    {
        // Arrange
        using var home = new TemporaryDirectory();
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(home.Path, "store")).FullName, "token");
        TokenFile.Write(path, Token);

        // Act
        var proof = Record.Exception(() => TokenFilePath.RequireHolds(path, home.Path, Token));

        // Assert
        proof.ShouldBeNull();
    }

    [UnixTheory]
    [InlineData("ghs_old", UnixFileMode.UserRead | UnixFileMode.UserWrite, "does not hold the token")]
    [InlineData(Token, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead, "wider than 0600")]
    [InlineData(null, UnixFileMode.None, "does not exist")]
    public void A_file_that_is_not_the_new_owner_only_token_fails_the_proof_without_showing_a_token(string? content, UnixFileMode mode, string expected)
    {
        // Arrange
        using var home = new TemporaryDirectory();
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(home.Path, "store")).FullName, "token");
        if (content is not null)
        {
            TokenFile.Write(path, content);
            File.SetUnixFileMode(path, mode);
        }

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<GitHubAppException>(() => TokenFilePath.RequireHolds(path, home.Path, Token));

        // Assert
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
        exception.Message.ShouldNotContain("ghs_", StringComparison.Ordinal);
    }

    [SymbolicLinkFact]
    public void A_token_file_that_a_link_replaced_fails_the_proof()
    {
        // Arrange
        using var home = new TemporaryDirectory();
        var real = Path.Combine(Directory.CreateDirectory(Path.Combine(home.Path, "store")).FullName, "token");
        TokenFile.Write(real, Token);
        var path = Path.Combine(home.Path, "store", "linked");
        File.CreateSymbolicLink(path, real);

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<GitHubAppException>(() => TokenFilePath.RequireHolds(path, home.Path, Token));

        // Assert
        exception.Message.ShouldContain("is a symbolic link", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative/home")]
    public void An_unknown_home_directory_refuses_every_token_file(string home)
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<GitHubAppException>(() => TokenFilePath.Resolve("/tmp/github-app/token", home, []));

        // Assert
        exception.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
    }
}
