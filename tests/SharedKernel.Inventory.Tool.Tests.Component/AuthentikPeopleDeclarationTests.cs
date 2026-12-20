namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the people section is validated completely before a credential is read or a request is sent.</summary>
public sealed class AuthentikPeopleDeclarationTests
{
    [Theory]
    [InlineData("email: alice@example.test", "email: not-an-address")]
    [InlineData("username: alice", "username: ' alice'")]
    [InlineData("username: alice", "username: bob")]
    [InlineData("email: bob@example.test", "email: ALICE@example.test")]
    [InlineData("groups: [family, admins]", "groups: []")]
    [InlineData("groups: [family, admins]", "groups: [family, family]")]
    [InlineData("  adminGroup: admins", "  adminGroup: admins\n  surprise: 1")]
    [InlineData("  adminGroup: admins", "  adminGroup: admins\n  members: []")]
    [InlineData("displayName: Alice Example", "name: Alice Example")]
    [InlineData("username: alice", "username: a/b")]
    [InlineData("username: alice", "username: -alice")]
    [InlineData("  adminGroup: admins", "  adminGroup: admins\n  offboarding: nope")]
    [InlineData("  adminGroup: admins", "  adminGroup: admins\n  defaultPath: ' padded '")]
    [InlineData("  adminGroup: admins", "  adminGroup: admins\n  handoff:\n    - ~")]
    public async Task An_invalid_declaration_is_refused_before_the_token_is_read_or_any_request_is_sent(string from, string to)
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        var declaration = AuthentikPeopleFixture.Declaration.Replace(from, to, StringComparison.Ordinal);

        // Act
        var result = await f.Run("plan", declaration);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid Authentik site declaration", StringComparison.Ordinal);
        f.SecretReads.ShouldBe(0);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_declaration_with_no_members_is_refused()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();

        // Act
        var result = await f.Run("plan", "version: 1\nserver: https://auth.test\noperator:\n  account: operator-example\n  tokenRef: AK_TOKEN_REF\npeople:\n  members: []\n");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid Authentik site declaration", StringComparison.Ordinal);
    }

    [Fact]
    public async Task More_people_than_the_tool_manages_are_refused()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        var members = string.Concat(Enumerable.Range(0, 1001).Select(static number => $"    - username: u{number}\n      displayName: U\n      email: u{number}@example.test\n      groups: [family]\n"));

        // Act
        var result = await f.Run("plan", "version: 1\nserver: https://auth.test\noperator:\n  account: operator-example\n  tokenRef: AK_TOKEN_REF\npeople:\n  members:\n" + members);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid Authentik site declaration", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_value_longer_than_the_limit_is_refused()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();

        // Act
        var result = await f.Run("plan", AuthentikPeopleFixture.Declaration.Replace("Alice Example", new string('x', 300), StringComparison.Ordinal));

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid Authentik site declaration", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_declaration_without_a_people_section_is_refused_by_every_people_command()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        var declaration = "version: 1\nserver: https://auth.test\noperator:\n  account: operator-example\n  tokenRef: AK_TOKEN_REF\n";

        // Act
        var result = await f.Run("plan", declaration);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("has no people section", StringComparison.Ordinal);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Placeholder_addresses_may_repeat_because_they_are_not_real_addresses()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        var declaration = AuthentikPeopleFixture.Declaration.Replace("alice@example.test", "CHANGE_ME@example.test", StringComparison.Ordinal).Replace("bob@example.test", "CHANGE_ME@example.test", StringComparison.Ordinal);

        // Act
        var result = await f.Run("plan", declaration);

        // Assert
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Fact]
    public async Task A_custom_path_is_used_for_new_accounts()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();

        // Act
        var result = await f.Run("apply", AuthentikPeopleFixture.Declaration.Replace("  adminGroup: admins", "  adminGroup: admins\n  defaultPath: household", StringComparison.Ordinal), ["--links-file", f.PathOf("links.txt")]);

        // Assert
        result.ExitCode.ShouldBe(0, result.Output);
        f.Server.User("alice")["path"]!.GetValue<string>().ShouldBe("household");
    }
}
