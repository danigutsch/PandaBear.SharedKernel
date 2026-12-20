using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a revoke deletes every token of the account, spares everyone else, and shows that the account's tokens no longer authenticate.</summary>
public sealed class OpenCloudRevokeTests
{
    [Fact]
    public async Task Revoke_deletes_every_token_of_the_account_and_leaves_other_accounts_and_the_administrator_alone()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Server.Issue("alice");
        fixture.Server.Issue("alice");
        var bobs = fixture.Server.Issue("bob");
        var admins = fixture.Server.Issue("admin");

        // Act
        var result = await fixture.Revoke("alice");

        // Assert
        result.Exit.ShouldBe(0, result.Error);
        result.Output.ShouldContain("2 token(s) revoked for alice", StringComparison.Ordinal);
        fixture.Server.Held("alice").ShouldBe(0);
        fixture.Server.Tokens.Select(token => token.Credential).ShouldBe([bobs, admins]);
        fixture.Server.Requests.Count(request => request is { Method: "DELETE", Account: "alice" }).ShouldBe(3);
        fixture.Server.Requests.Where(request => request.Method == "DELETE").All(request => request.Account == "alice").ShouldBeTrue();
        fixture.Switch.Steps.ShouldBe(["apply on", "restart", "apply off", "restart"]);
    }

    [Fact]
    public async Task Revoke_ends_by_proving_that_the_sweeps_own_token_no_longer_authenticates()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Server.Issue("alice");

        // Act
        var result = await fixture.Revoke("alice");

        // Assert
        result.Exit.ShouldBe(0, result.Error);
        var last = fixture.Server.Requests[^1];
        last.Method.ShouldBe("PROPFIND");
        last.Account.ShouldBe("alice");
        fixture.Server.Held("alice").ShouldBe(0);
    }

    [Fact]
    public async Task An_account_that_holds_no_tokens_is_swept_cleanly()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();

        // Act
        var result = await fixture.Revoke("bob");

        // Assert
        result.Exit.ShouldBe(0, result.Error);
        result.Output.ShouldContain("0 token(s) revoked for bob", StringComparison.Ordinal);
        fixture.Server.Tokens.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_account_off_the_roster_can_still_be_revoked_because_this_is_the_offboarding_step()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Server.Accounts.Add("carol");
        fixture.Server.Issue("carol");

        // Act
        var result = await fixture.Revoke("carol");

        // Assert
        result.Exit.ShouldBe(0, result.Error);
        fixture.Server.Held("carol").ShouldBe(0);
    }

    [Fact]
    public async Task A_wrong_administrator_token_changes_nothing_and_never_turns_impersonation_on()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Server.Issue("alice");
        fixture.Environment["OC_ADMIN_TOKEN"] = "wrong";

        // Act
        var result = await fixture.Revoke("alice");

        // Assert
        result.Exit.ShouldBe(1);
        fixture.Server.Held("alice").ShouldBe(1);
        fixture.Switch.Steps.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_mint_that_fails_leaves_the_tokens_alone_and_the_switch_off()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Server.Issue("alice");
        fixture.Server.Accounts.Remove("alice");

        // Act
        var result = await fixture.Revoke("alice");

        // Assert
        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("Minting failed", StringComparison.Ordinal);
        fixture.Server.Held("alice").ShouldBe(1);
        fixture.Switch.Steps.ShouldBe(["apply on", "restart", "apply off", "restart"]);
    }

    [Fact]
    public async Task A_delete_that_fails_reports_an_incomplete_sweep_and_counts_what_remains()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Server.Issue("alice");
        fixture.Server.Issue("alice");
        fixture.Server.Undeletable.Add("00000000-0000-0000-0000-000000000002");

        // Act
        var result = await fixture.Revoke("alice");

        // Assert
        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("INCOMPLETE", StringComparison.Ordinal);
        result.Error.ShouldContain("00000000-0000-0000-0000-000000000002", StringComparison.Ordinal);
        result.Output.ShouldContain("Revoked 00000000-0000-0000-0000-000000000001 for alice", StringComparison.Ordinal);
        fixture.Server.Held("alice").ShouldBe(2);
    }

    [Fact]
    public async Task A_token_that_cannot_be_told_from_the_sweeps_own_stops_before_deleting_anything()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        var other = fixture.Server.Issue("alice");
        fixture.Server.Overrides["POST /auth-app/tokens"] = (HttpStatusCode.OK, $$"""{"token":"{{other}}","created_date":"x","expiration_date":"y"}""");

        // Act
        var result = await fixture.Revoke("alice");

        // Assert
        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("could not tell its own token", StringComparison.Ordinal);
        fixture.Server.Requests.ShouldNotContain(request => request.Method == "DELETE");
    }

    [Fact]
    public async Task A_token_list_that_still_holds_others_after_the_sweep_is_reported_incomplete()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Server.Issue("alice");
        fixture.Server.Overrides["DELETE /auth-app/tokens as alice"] = (HttpStatusCode.OK, "{}");

        // Act
        var result = await fixture.Revoke("alice");

        // Assert
        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("still holds 1 other token(s)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sweep_token_that_still_authenticates_after_its_deletion_fails_the_proof()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Server.Overrides["DELETE /auth-app/tokens as bob"] = (HttpStatusCode.OK, "{}");

        // Act
        var result = await fixture.Revoke("bob");

        // Assert
        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("still authenticates", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"not":"a list"}""", "no token list")]
    [InlineData("not json", "no JSON")]
    [InlineData("""[{"label":"no id"}]""", "without an identifier")]
    public async Task A_token_list_of_the_wrong_shape_stops_the_sweep(string body, string reason)
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Server.Overrides["GET /auth-app/tokens as alice"] = (HttpStatusCode.OK, body);

        // Act
        var result = await fixture.Revoke("alice");

        // Assert
        result.Exit.ShouldBe(2);
        result.Error.ShouldContain(reason, StringComparison.Ordinal);
        fixture.Switch.Steps.ShouldBe(["apply on", "restart", "apply off", "restart"]);
    }

    [Fact]
    public async Task A_lost_connection_during_the_sweep_is_reported_as_possibly_incomplete()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Server.Issue("alice");
        fixture.Server.Faults.Add("DELETE /auth-app/tokens as alice");

        // Act
        var result = await fixture.Revoke("alice");

        // Assert
        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("INCOMPLETE", StringComparison.Ordinal);
        fixture.Server.Held("alice").ShouldBe(2);
    }

    [Fact]
    public async Task An_oversized_answer_is_refused()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        fixture.Server.Overrides["GET /auth-app/tokens as alice"] = (HttpStatusCode.OK, new string('x', 300_000));

        // Act
        var result = await fixture.Revoke("alice");

        // Assert
        result.Exit.ShouldBe(2);
        result.Error.ShouldContain("oversized", StringComparison.Ordinal);
    }
}
