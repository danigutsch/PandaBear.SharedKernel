namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards how the token of a forge is read from the credentials of git.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class GitCredentialTests
{
    private static readonly Uri Forge = new("https://forge.example:8443/");

    [Fact]
    public async Task The_password_is_read_without_a_prompt()
    {
        // Arrange
        var git = new GitAnswer(0, "protocol=https\nusername=someone\npassword=from-git\n");

        // Act
        var token = await GitCredential.Find(git.Ask, ".", Forge, TestContext.Current.CancellationToken);

        // Assert
        token.ShouldBe("from-git");
        git.Input.ShouldBe("protocol=https\nhost=forge.example:8443\n\n");
        var call = git.Call.ShouldNotBeNull();
        call.ArgumentList.ShouldBe(["-c", "core.askPass=", "-c", "credential.interactive=false", "credential", "fill"]);
        call.Environment["GIT_TERMINAL_PROMPT"].ShouldBe("0");
    }

    [Fact]
    public async Task Without_a_credential_there_is_no_token()
    {
        // Arrange
        var git = new GitAnswer(128, string.Empty);

        // Act
        var token = await GitCredential.Find(git.Ask, ".", Forge, TestContext.Current.CancellationToken);

        // Assert
        token.ShouldBeNull();
    }

    [Theory]
    [InlineData("password=\n")]
    [InlineData("password=from\u001bgit\n")]
    [InlineData("username=someone\n")]
    public async Task A_password_that_is_no_token_is_refused_and_not_shown(string answer)
    {
        // Arrange
        var git = new GitAnswer(0, answer);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidDataException>(
            async () => await GitCredential.Find(git.Ask, ".", Forge, TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldStartWith("The git credential of https://forge.example:8443/ holds no usable password", StringComparison.Ordinal);
        exception.Message.ShouldNotContain("from", StringComparison.Ordinal);
    }
}
