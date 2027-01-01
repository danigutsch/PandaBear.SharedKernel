namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards how the forge and the repository are read from the URL of a remote.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class GitRemoteAddressTests
{
    [Theory]
    [InlineData("https://forge.example/team/project.git", "https://forge.example/")]
    [InlineData("https://someone@forge.example:8443/team/project/", "https://forge.example:8443/")]
    [InlineData("ssh://git@forge.example:2222/team/project.git", "https://forge.example/")]
    [InlineData("git@forge.example:team/project.git", "https://forge.example/")]
    public async Task The_URL_names_the_forge_and_the_repository(string remote, string expected)
    {
        // Arrange
        var git = new GitAnswer(0, remote + "\n");

        // Act
        var (forgejo, repository) = await GitRemoteAddress.Read(git.Ask, ".", "origin", TestContext.Current.CancellationToken);

        // Assert
        forgejo.AbsoluteUri.ShouldBe(expected, "an SSH port says nothing about HTTPS, and an HTTPS port is kept");
        repository.ShouldBe("team/project");
        git.Call.ShouldNotBeNull().ArgumentList.ShouldBe(["remote", "get-url", "--all", "--", "origin"]);
    }

    [Theory]
    [InlineData("http://forge.example/team/project.git")]
    [InlineData("https://someone:private-detail@forge.example/team/project.git")]
    [InlineData("https://forge.example/sub/team/project.git")]
    [InlineData("C:/work/project")]
    [InlineData("../project")]
    public async Task Another_form_is_refused_without_showing_the_URL(string remote)
    {
        // Arrange
        var git = new GitAnswer(0, remote);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidDataException>(
            async () => await GitRemoteAddress.Read(git.Ask, ".", "origin", TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldBe("The URL of the Git remote 'origin' is not https://host/owner/name, ssh://host/owner/name or host:owner/name, so the forge cannot be read from it. Pass --forge and --repository.");
    }

    [Theory]
    [InlineData(2, "")]
    [InlineData(0, "")]
    [InlineData(0, "https://forge.example/team/project\nhttps://forge.example/team/other\n")]
    public async Task A_remote_without_one_URL_is_refused(int exitCode, string output)
    {
        // Arrange
        var git = new GitAnswer(exitCode, output);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidDataException>(
            async () => await GitRemoteAddress.Read(git.Ask, ".", "origin", TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldBe("The Git remote 'origin' has no single URL, so the forge cannot be read from it. Pass --forge and --repository.");
    }
}
