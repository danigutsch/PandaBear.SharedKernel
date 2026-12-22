namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that every malformed restore declaration is refused before a file is opened or a request is made.</summary>
public sealed class OpenCloudRestoreDeclarationTests
{
    [Theory]
    [InlineData("version: 2\nserver: https://s.example.test/\naccount: admin\nappTokenFile: /x\n")]
    [InlineData("version: 1\nserver: https://s.example.test/\nappTokenFile: /x\n")]
    [InlineData("version: 1\nserver: https://s.example.test/\naccount: admin\n")]
    [InlineData("version: 1\nserver: https://s.example.test/\naccount: admin\nappTokenFile: /x\nextra: 1\n")]
    [InlineData("version: 1\nserver: http://scratch.example.test/\naccount: admin\nappTokenFile: /x\n")]
    [InlineData("version: 1\nserver: https://s.example.test/\naccount: \"a:b\"\n")]
    [InlineData("version: 1\nserver: https://s.example.test/\naccount: admin\nappTokenFile: /x\nminimumDrives: 0\n")]
    [InlineData("version: 1\nserver: https://s.example.test/\naccount: admin\nappTokenFile: /x\nminimumDrives: many\n")]
    [InlineData("version: 1\nserver: https://s.example.test/\naccount: admin\nappTokenFile: /x\nfiles: [{path: a, sha256: nothex}]\n")]
    [InlineData("version: 1\nserver: https://s.example.test/\naccount: admin\nappTokenFile: /x\nfiles: [{path: /a, sha256: 0000000000000000000000000000000000000000000000000000000000000000}]\n")]
    [InlineData("version: 1\nserver: https://s.example.test/\naccount: admin\nappTokenFile: /x\nfiles: [{path: a/../b, sha256: 0000000000000000000000000000000000000000000000000000000000000000}]\n")]
    [InlineData("version: 1\nserver: https://s.example.test/\naccount: admin\nappTokenFile: /x\nfiles: [{path: a//b, sha256: 0000000000000000000000000000000000000000000000000000000000000000}]\n")]
    [InlineData("version: 1\nserver: https://s.example.test/\naccount: admin\nappTokenFile: /x\nfiles: [{path: 'a\\b', sha256: 0000000000000000000000000000000000000000000000000000000000000000}]\n")]
    [InlineData("version: 1\nserver: https://s.example.test/\naccount: admin\nappTokenFile: /x\nfiles: [{path: a, sha256: 0000000000000000000000000000000000000000000000000000000000000000}, {path: a, sha256: 0000000000000000000000000000000000000000000000000000000000000000}]\n")]
    [InlineData("version: 1\nserver: https://s.example.test/\naccount: admin\nappTokenFile: /x\nfiles: [{path: a, sha256: ABCDEF0000000000000000000000000000000000000000000000000000000000}]\n")]
    public async Task A_malformed_declaration_is_refused_without_a_request(string declaration)
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();

        // Act
        var result = await fixture.Verify(declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFail(2, "Invalid OpenCloud restore declaration");
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_declaration_is_refused()
    {
        // Arrange
        using var fixture = new OpenCloudRestoreFixture();

        var result = await fixture.Verify("version: 1\n", "--timeout", "30");
        result.ShouldNotLeakSecrets();

        // Act
        var absent = await fixture.VerifyFile(fixture.InDirectory("absent.yml"));

        // Assert
        absent.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        absent.ExitCode.ShouldBe(2);
    }
}
