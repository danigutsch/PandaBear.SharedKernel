namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that offboarding disables first, strips groups, never deletes, and refuses before any change.</summary>
public sealed class AuthentikPeopleOffboardTests
{
    private static readonly string Gone = AuthentikPeopleFixture.Declaration.Replace("""
            - username: bob
              displayName: Bob Example
              email: bob@example.test
              groups: [family]
        """, string.Empty, StringComparison.Ordinal);

    [Fact]
    public async Task The_report_names_the_steps_and_what_is_left_and_changes_nothing()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();

        // Act
        var result = await f.Run("offboard", Gone, ["--person", "bob"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("people offboard report: bob", StringComparison.Ordinal);
        result.Output.ShouldContain("OK: the declaration no longer declares them.", StringComparison.Ordinal);
        result.Output.ShouldContain("groups: family", StringComparison.Ordinal);
        result.Output.ShouldContain("3. Delete their file-share account   [operator]", StringComparison.Ordinal);
        result.Output.ShouldContain("LEFT, deliberately", StringComparison.Ordinal);
        result.Output.ShouldContain("Nothing was changed.", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Ack_disables_the_account_first_then_removes_every_group_and_never_deletes_anything()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.AddDevice("totp", "bob");
        var alice = f.Server.User("alice").ToJsonString();
        var bobPk = f.Server.UserKey("bob");

        // Act
        var result = await f.Run("offboard", Gone, ["--person", "bob", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Server.Writes.ToArray().ShouldBe([$"PATCH /api/v3/core/users/{bobPk}/", "POST /api/v3/core/groups/g-family/remove_user/"]);
        f.Server.Writes.ShouldNotContain(static write => write.StartsWith("DELETE", StringComparison.Ordinal));
        f.Server.User("bob")["is_active"]!.GetValue<bool>().ShouldBeFalse();
        f.Server.GroupsOf("bob").ShouldBeEmpty();
        f.Server.Has("bob").ShouldBeTrue();
        f.Server.DevicesOf("bob").Length.ShouldBe(1);
        f.Server.User("alice").ToJsonString().ShouldBe(alice);
        result.Output.ShouldContain("account disabled (not deleted, for the audit trail)", StringComparison.Ordinal);
        result.Output.ShouldContain("OK bob: read back, disabled with no group.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ack_refuses_while_the_person_is_still_declared_and_changes_nothing()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();

        // Act
        var result = await f.Run("offboard", extra: ["--person", "bob", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("STILL DECLARED", StringComparison.Ordinal);
        result.Output.ShouldContain("bob is still declared, refusing to revoke", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Ack_refuses_the_account_of_the_token_in_use_and_changes_nothing()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();

        // Act
        var result = await f.Run("offboard", Gone, ["--person", "root", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("owns the API token in use, refusing to revoke", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
        f.Server.User("root")["is_active"]!.GetValue<bool>().ShouldBeTrue();
    }

    [Fact]
    public async Task An_already_disabled_account_still_has_its_groups_removed()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.Server.AddUser("dave", "Dave", "dave@example.test", ["family", "archive"], active: false);

        // Act
        var result = await f.Run("offboard", Gone, ["--person", "dave", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("already disabled", StringComparison.Ordinal);
        f.Server.Writes.ShouldNotContain(static write => write.StartsWith("PATCH", StringComparison.Ordinal));
        f.Server.GroupsOf("dave").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_person_with_no_account_is_reported_and_is_not_an_error()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();

        // Act
        var result = await f.Run("offboard", Gone, ["--person", "nobody", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("no live Authentik user by that name", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_change_that_did_not_take_effect_is_caught_by_the_read_back()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.IgnoreWrites = true;

        // Act
        var result = await f.Run("offboard", Gone, ["--person", "bob", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL bob: read back, the account is still active or still holds groups", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_group_that_cannot_be_resolved_is_left_in_place_and_fails_the_read_back()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.Server.AddUser("dave", "Dave", "dave@example.test", ["family", "archive"]);
        f.Server.ForgetGroup("archive");

        // Act
        var result = await f.Run("offboard", Gone, ["--person", "dave", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("WARN dave: unknown group archive, left in place", StringComparison.Ordinal);
        f.Server.GroupsOf("dave").ShouldBe(["archive"]);
    }

    [Fact]
    public async Task Offboarding_a_person_who_is_not_named_is_a_usage_error_before_any_request()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();

        // Act
        var result = await f.Run("offboard", Gone);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldNotBe(0);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failed_read_back_goes_to_standard_error_and_the_steps_stay_on_standard_output()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.IgnoreWrites = true;

        // Act
        var result = await f.RunStreams("offboard", Gone, ["--person", "bob", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldBe("FAIL bob: read back, the account is still active or still holds groups\n");
        result.Output.ShouldContain("OK bob: account disabled (not deleted, for the audit trail)", StringComparison.Ordinal);
        result.Output.ShouldNotContain("FAIL", StringComparison.Ordinal);
    }
}
