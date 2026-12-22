using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that plan, apply and verify converge the declared people, set no password, and leave every undeclared account alone.</summary>
public sealed class AuthentikPeopleReconcileTests
{
    [Fact]
    public async Task Plan_reports_the_pending_work_and_never_writes()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.Server.AddUser("carol", "Carol", "carol@example.test", ["archive"]);

        // Act
        var result = await f.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("DRIFT alice: missing (would create)", StringComparison.Ordinal);
        result.Output.ShouldContain("DRIFT bob: missing (would create)", StringComparison.Ordinal);
        result.Output.ShouldContain("NOTE carol: account is not declared (left alone)", StringComparison.Ordinal);
        result.Output.ShouldContain("NOTE root: account is not declared (superuser) (left alone)", StringComparison.Ordinal);
        result.Output.ShouldContain("PENDING", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Verify_fails_before_apply_and_passes_after_it()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();

        // Act, Assert
        var beforeApply = await f.Run("verify");
        beforeApply.ShouldNotLeakSecrets();
        beforeApply.ExitCode.ShouldBe(1);
        var applied = await f.Run("apply", extra: ["--links-file", f.PathOf("links.txt")]);
        applied.ShouldNotLeakSecrets();
        applied.ExitCode.ShouldBe(0);
        var after = await f.Run("verify");
        after.ShouldNotLeakSecrets();
        after.ExitCode.ShouldBe(0, after.Output);
        after.Output.ShouldContain("OK live users and groups match the declaration", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Apply_creates_the_people_with_exactly_their_groups_and_no_password_and_writes_the_links_to_an_owner_only_file()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        var links = f.PathOf("links.txt");

        // Act
        var result = await f.Run("apply", extra: ["--links-file", links]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Server.GroupsOf("alice").ShouldBe(["admins", "family"]);
        f.Server.GroupsOf("bob").ShouldBe(["family"]);
        f.Server.User("alice")["path"]!.GetValue<string>().ShouldBe("users");
        f.Server.User("alice")["is_active"]!.GetValue<bool>().ShouldBeTrue();
        result.Output.ShouldContain("OK minted 2 set-password link(s)", StringComparison.Ordinal);
        var card = await File.ReadAllTextAsync(links, TestContext.Current.CancellationToken);
        card.ShouldContain("=== alice ===", StringComparison.Ordinal);
        card.ShouldContain("Your login username: alice", StringComparison.Ordinal);
        card.ShouldContain(FakePeopleAuthentik.Link, StringComparison.Ordinal);
        card.ShouldContain("2. Create your master password in the vault.", StringComparison.Ordinal);
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(links).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        f.Server.Writes.ShouldNotContain(static write => write.Contains("DELETE", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Apply_does_not_write_a_links_file_when_authentik_emails_the_link_itself()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.Server.EmailStatus = HttpStatusCode.OK;
        var links = f.PathOf("links.txt");

        // Act
        var result = await f.Run("apply", extra: ["--links-file", links]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK alice: Authentik emailed the set-password link", StringComparison.Ordinal);
        File.Exists(links).ShouldBeFalse();
        f.Server.Writes.ShouldNotContain(static write => write.Contains("/recovery/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Apply_sets_only_the_managed_fields_converges_groups_exactly_and_leaves_undeclared_accounts_untouched()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.Server.AddUser("alice", "Old Name", "old@example.test", ["family", "archive"], active: false);
        f.Server.AddUser("bob", "Bob Example", "bob@example.test", ["family"]);
        f.Server.AddUser("carol", "Carol", "carol@example.test", ["archive"]);
        var carol = f.Server.User("carol").ToJsonString();
        var root = f.Server.User("root").ToJsonString();

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK alice: updated email, is_active, name", StringComparison.Ordinal);
        f.Server.User("alice")["name"]!.GetValue<string>().ShouldBe("Alice Example");
        f.Server.User("alice")["is_active"]!.GetValue<bool>().ShouldBeTrue();
        f.Server.GroupsOf("alice").ShouldBe(["admins", "family"]);
        f.Server.User("carol").ToJsonString().ShouldBe(carol);
        f.Server.User("root").ToJsonString().ShouldBe(root);
        f.Server.Writes.ShouldNotContain(static write => write.Contains("/recovery", StringComparison.Ordinal));
        f.Server.Requests.Count(static r => r.Method == "POST" && r.Path.Contains("/remove_user/", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public async Task A_second_plan_after_apply_is_empty()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();

        // Act
        var result = await f.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldNotContain("DRIFT", StringComparison.Ordinal);
        result.Output.ShouldContain("OK live users and groups match the declaration", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task One_changed_declared_item_yields_a_plan_naming_only_that_item()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();

        // Act
        var result = await f.Run("plan", AuthentikPeopleFixture.Declaration.Replace("Bob Example", "Robert Example", StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldContain("DRIFT bob: name 'Bob Example' -> 'Robert Example'", StringComparison.Ordinal);
        result.Output.Split('\n').Count(static line => line.StartsWith("DRIFT", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public async Task Apply_needing_links_refuses_without_a_links_file_and_changes_nothing()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("pass --links-file, nothing was changed", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Apply_refuses_while_a_declared_group_is_missing_and_changes_nothing()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();

        // Act
        var result = await f.Run("apply", AuthentikPeopleFixture.Declaration.Replace("groups: [family]", "groups: [family, ghost]", StringComparison.Ordinal), ["--links-file", f.PathOf("links.txt")]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("declared groups are missing in Authentik, nothing was changed: ghost", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
        var planned = await f.Run("plan", AuthentikPeopleFixture.Declaration.Replace("groups: [family]", "groups: [family, ghost]", StringComparison.Ordinal));
        planned.ShouldNotLeakSecrets();
        planned.Output.ShouldContain("WARN group ghost", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wrong_token_fails_without_changing_anything_and_the_retry_succeeds()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        var links = f.PathOf("links.txt");

        // Act
        var denied = await f.Run("apply", extra: ["--links-file", links], token: "wrong-token");

        // Assert
        denied.ShouldNotLeakSecrets();
        denied.ExitCode.ShouldBe(2);
        denied.Output.ShouldContain("(HTTP 403)", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
        f.Server.Has("alice").ShouldBeFalse();
        var applied = await f.Run("apply", extra: ["--links-file", links]);
        applied.ShouldNotLeakSecrets();
        applied.ExitCode.ShouldBe(0);
        f.Server.Has("alice").ShouldBeTrue();
    }

    [Fact]
    public async Task Apply_fails_when_the_read_back_does_not_match()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.Server.AddUser("alice", "Old Name", "alice@example.test", ["family", "admins"]);
        f.Server.AddUser("bob", "Bob Example", "bob@example.test", ["family"]);
        f.Server.IgnoreWrites = true;

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("--- re-verify ---", StringComparison.Ordinal);
        result.Output.ShouldContain("PENDING", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task A_missing_recovery_flow_is_reported_and_fails_the_run(HttpStatusCode status)
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.Server.MintStatus = status;

        // Act
        var result = await f.Run("apply", extra: ["--links-file", f.PathOf("links.txt")]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL alice: no set-password link, Authentik would not mint one (does the active brand have a recovery flow?)", StringComparison.Ordinal);
        File.Exists(f.PathOf("links.txt")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_recovery_answer_without_a_link_fails_the_run_without_assuming_state()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.Server.MintBody = "{}";

        // Act
        var result = await f.Run("apply", extra: ["--links-file", f.PathOf("links.txt")]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotConfirm();
    }

    [Fact]
    public async Task A_links_file_that_cannot_be_written_fails_and_discards_the_links()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();

        // Act
        var result = await f.Run("apply", extra: ["--links-file", f.PathOf("missing-directory/links.txt")]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL the links file could not be written", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_dropped_connection_fails_the_run_without_assuming_state()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.Server.Fault = new HttpRequestException("connection lost");

        // Act
        var result = await f.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotConfirm();
    }

    [Fact]
    public async Task Listings_are_read_page_by_page()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.PageSize = 1;

        // Act
        var result = await f.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Fact]
    public async Task A_person_without_a_password_date_is_noted_and_gets_a_link_on_apply()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.Server.AddUser("alice", "Alice Example", "alice@example.test", ["family", "admins"], password: false);
        f.Server.AddUser("bob", "Bob Example", "bob@example.test", ["family"]);

        // Act
        var plan = await f.Run("plan");

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.Output.ShouldContain("NOTE alice: no password set yet", StringComparison.Ordinal);
        var result = await f.Run("apply", extra: ["--links-file", f.PathOf("links.txt")]);
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        var card = await File.ReadAllTextAsync(f.PathOf("links.txt"), TestContext.Current.CancellationToken);
        card.ShouldContain("=== alice ===", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_link_that_cannot_be_minted_is_a_failure_on_standard_error()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.Server.MintStatus = HttpStatusCode.NotFound;

        // Act
        var result = await f.RunStreams("apply", extra: ["--links-file", f.PathOf("links.txt")]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldBe("FAIL alice: no set-password link, Authentik would not mint one (does the active brand have a recovery flow?)\n");
        result.Output.ShouldContain("OK alice: created", StringComparison.Ordinal);
        result.Output.ShouldNotContain("FAIL", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_links_file_that_cannot_be_written_is_a_failure_on_standard_error()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();

        // Act
        var result = await f.RunStreams("apply", extra: ["--links-file", f.PathOf("missing-directory/links.txt")]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldBe("FAIL the links file could not be written; the minted links were discarded\n");
        result.Output.ShouldNotContain("FAIL", StringComparison.Ordinal);
    }
}
