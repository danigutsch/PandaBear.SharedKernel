namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a blocking declaration is validated completely before a credential is read or the server is contacted.</summary>
public sealed class AdblockDeclarationTests
{
    [Theory]
    [InlineData("version: 1", "version: 2")]
    [InlineData("version: 1", "version: '1'")]
    [InlineData("mode: enforce", "mode: enforced")]
    [InlineData("type: AnyAddress", "type: Refused")]
    [InlineData("enabled: true", "enabled: yes")]
    [InlineData("enabled: true", "enabled: 'true'")]
    [InlineData("endpoint: http://dns-admin.example.test:5380", "endpoint: ftp://dns-admin.example.test")]
    [InlineData("endpoint: http://dns-admin.example.test:5380", "endpoint: http://dns-admin.example.test/path")]
    [InlineData("endpoint: http://dns-admin.example.test:5380", "endpoint: http://user@dns-admin.example.test")]
    [InlineData("passwordRef: TECHNITIUM_TEST_PASSWORD", "passwordRef: SECRET=value")]
    [InlineData("passwordRef: TECHNITIUM_TEST_PASSWORD", "passwordRef: 9LIVES")]
    [InlineData("username: admin", "username: ' admin'")]
    [InlineData("bypass: [192.0.2.99]", "bypass: [192.0.2.99, 192.0.2.99]")]
    [InlineData("bypass: [192.0.2.99]", "bypass: ['192.0.2.1,192.0.2.2']")]
    [InlineData("bypass: [192.0.2.99]", "bypass: ")]
    [InlineData("bypass: [192.0.2.99]", "bypass: 192.0.2.99")]
    [InlineData("bypass: [192.0.2.99]", "bypass: [~]")]
    [InlineData("allow: [media.example.test, shop.example.test]", "allow: [media.example.test, MEDIA.example.test.]")]
    [InlineData("allow: [media.example.test, shop.example.test]", "allow: [media.example.test, tracker.example.test]")]
    [InlineData("allow: [media.example.test, shop.example.test]", "allow: ['bad name.example.test']")]
    [InlineData("allow: [media.example.test, shop.example.test]", "allow: [a..example.test]")]
    [InlineData("probe: ads.example.test", "probe: ''")]
    [InlineData("allow: [media.example.test, shop.example.test]", "allow: [a123456789012345678901234567890123456789012345678901234567890123.example.test]")]
    [InlineData("https://lists.example.test/ads.txt?key=private-list-key", "ftp://lists.example.test/ads.txt")]
    [InlineData("https://lists.example.test/ads.txt?key=private-list-key", "https://reader@lists.example.test/ads.txt")]
    [InlineData("https://lists.example.test/ads.txt?key=private-list-key", "https://lists.example.test/ads.txt#section")]
    [InlineData("https://lists.example.test/ads.txt?key=private-list-key", "not-a-url")]
    [InlineData("https://lists.example.test/ads.txt?key=private-list-key", "'https://lists.example.test/a.txt, https://lists.example.test/b.txt'")]
    [InlineData("  - Review the verify output", "  - ~")]
    [InlineData("prerequisites:", "prerequisites: !tagged")]
    [InlineData("probe: ads.example.test", "probe: ads.example.test\n  extra: field")]
    [InlineData("mode: enforce", "mode: enforce\nmode: enforce")]
    [InlineData("blocking:", "blocking: &anchor")]
    public async Task Invalid_declarations_never_read_a_credential_or_contact_the_server(string source, string invalid)
    {
        // Arrange
        using var fixture = new AdblockFixture();

        // Act
        var data = AdblockFixture.Declaration.Replace(source, invalid, StringComparison.Ordinal);

        // Assert
        data.ShouldNotBe(AdblockFixture.Declaration);

        var result = await fixture.Run("plan", data);
        result.ShouldNotLeakSecrets();

        result.ShouldRefuse("Invalid Technitium adblock declaration");
        fixture.ShouldNotHaveBeenContacted();
    }

    [Theory]
    [InlineData("")]
    [InlineData("version: 1\n")]
    [InlineData("- a\n- b\n")]
    [InlineData("version: [1")]
    public async Task Unusable_files_are_rejected_without_contact(string content)
    {
        // Arrange
        using var fixture = new AdblockFixture();

        // Act
        var result = await fixture.Run("verify", content);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_file_is_rejected_without_contact()
    {
        // Arrange
        using var fixture = new AdblockFixture();

        // Act
        var result = await fixture.RunMissing("verify");

        // Assert
        result.Exit.ShouldBe(2);
        result.Error.ShouldContain("Invalid Technitium adblock declaration", StringComparison.Ordinal);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_oversized_file_is_rejected_without_contact()
    {
        // Arrange
        using var fixture = new AdblockFixture();

        // Act
        var result = await fixture.Run("verify", AdblockFixture.Declaration + new string('#', 270_000));

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_declaration_with_a_byte_order_mark_is_accepted()
    {
        // Arrange
        using var fixture = AdblockFixture.Converged();

        // Act
        var result = await fixture.Run("plan", "﻿" + AdblockFixture.Declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0);
    }
}
