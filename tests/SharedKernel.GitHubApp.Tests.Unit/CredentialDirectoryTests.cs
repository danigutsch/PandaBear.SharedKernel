namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests that credentials are used only from a directory that no symbolic link leads to.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class CredentialDirectoryTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Credentials_in_a_real_directory_are_read_whether_the_home_directory_is_known_or_not(bool isHomeKnown)
    {
        // Arrange
        using var home = new TemporaryHome();
        var files = TemporaryHome.Install(Path.Combine(home.Path, "store"));
        var told = isHomeKnown ? home.Path : string.Empty;

        // Act
        using var identity = CredentialDirectory.Load(files, told);

        // Assert
        identity.Credentials.ShouldBe(new AppCredentials(11, 22));
        CredentialDirectory.Inspect(files, told).ShouldAllSatisfy(static finding => finding.IsProblem.ShouldBeFalse(finding.Message));
    }

    [SymbolicLinkFact]
    public void A_link_above_the_directory_is_reported_and_refused()
    {
        // Arrange
        using var home = new TemporaryHome();
        TemporaryHome.Install(Path.Combine(home.Path, "real", "store"));
        var link = Path.Combine(home.Path, "linked");
        Directory.CreateSymbolicLink(link, Path.Combine(home.Path, "real"));
        var files = new CredentialFiles(Path.Combine(link, "store"));

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<GitHubAppException>(() => CredentialDirectory.Load(files, home.Path).Dispose());

        // Assert
        exception.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
        exception.Message.ShouldContain($"through the symbolic link '{link}'", StringComparison.Ordinal);
        var first = CredentialDirectory.Inspect(files, home.Path)[0];
        first.IsProblem.ShouldBeTrue();
        first.Message.ShouldContain($"through the symbolic link '{link}'", StringComparison.Ordinal);
    }
}
