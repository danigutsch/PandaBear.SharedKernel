using System.Runtime.Versioning;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the restore credential comes only from a private app-token file, never from the restored administrator password, and that anything unsafe or incomplete fails.</summary>
public sealed class OpenCloudRestoreCredentialTests
{
    [Fact]
    public async Task A_token_the_instance_does_not_accept_fails_the_login_and_the_declaration_has_no_password_alternative()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        var path = await fixture.WritePrivate("bogus.token", "not-a-token\n");

        // Act
        var result = await fixture.Verify(fixture.Declaration(token: path));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldNotContain("not-a-token", StringComparison.Ordinal);
        result.Error.ShouldNotContain("not-a-token", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_private_app_token_file_logs_in()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        var token = fixture.Server.Issue("admin");
        var path = await fixture.WritePrivate("admin.token", token + "\n");

        // Act
        var result = await fixture.Verify(fixture.Declaration(token: path));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n")]
    public async Task An_empty_app_token_file_is_refused(string content)
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        var path = await fixture.WritePrivate("admin.token", content);

        // Act
        var result = await fixture.Verify(fixture.Declaration(token: path));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "missing or unsafe");
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_app_token_file_that_does_not_exist_or_is_a_directory_is_refused()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();

        var absent = await fixture.Verify(fixture.Declaration(token: fixture.InDirectory("absent.token")));
        absent.ShouldNotLeakSecrets();

        // Act
        var directory = await fixture.Verify(fixture.Declaration(token: Path.GetDirectoryName(fixture.TokenFile)!));

        // Assert
        directory.ShouldNotLeakSecrets();
        absent.ExitCode.ShouldBe(2);
        directory.ShouldBeRefusedBeforeAnyRequest(fixture.Server);
    }

    [Fact]
    public async Task An_app_token_file_larger_than_the_limit_is_refused()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        var path = await fixture.WritePrivate("big.token", new string('t', 5000));

        // Act
        var result = await fixture.Verify(fixture.Declaration(token: path));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedBeforeAnyRequest(fixture.Server);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task An_app_token_file_that_other_users_can_read_is_refused()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        var token = fixture.Server.Issue("admin");
        var path = await fixture.WritePrivate("open.token", token);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);

        // Act
        var result = await fixture.Verify(fixture.Declaration(token: path));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "missing or unsafe");
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_symbolic_link_to_a_private_token_file_is_refused()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();
        var target = await fixture.WritePrivate("real.token", fixture.Server.Issue("admin"));
        var link = fixture.InDirectory("link.token");
        File.CreateSymbolicLink(link, target);

        // Act
        var result = await fixture.Verify(fixture.Declaration(token: link));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "missing or unsafe");
        fixture.Server.Requests.ShouldBeEmpty();
    }
}
