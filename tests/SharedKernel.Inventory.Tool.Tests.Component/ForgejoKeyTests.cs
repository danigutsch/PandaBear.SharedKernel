using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that declared SSH keys converge on existing accounts, compare by key material, and never move or remove a key.</summary>
public sealed class ForgejoKeyTests
{
    private static readonly string Alice = SshKeys.Make(1, "alice@laptop");
    private static readonly string Bob = SshKeys.Make(2);

    [Fact]
    public async Task Plan_reports_a_missing_key_and_a_person_without_an_account_and_writes_nothing()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act
        var result = await f.Run("access", "plan", ForgejoDeclarations.WithKeys(("alice", [Alice]), ("carol", [Bob])));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain($"DRIFT alice: declared ssh key {SshKeys.Fingerprint(Alice)} missing (would add)", StringComparison.Ordinal);
        result.Output.ShouldContain("NOTE carol: declared ssh keys wait for first login", StringComparison.Ordinal);
        f.Forge.Writes.ShouldBeEmpty();
        var verification = await f.Run("access", "verify", ForgejoDeclarations.WithKeys(("alice", [Alice])));
        verification.ShouldNotLeakSecrets();
        verification.ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task Apply_adds_the_key_under_its_comment_and_a_second_plan_is_empty()
    {
        // Arrange
        using var f = new ForgejoFixture();
        var declaration = ForgejoDeclarations.WithKeys(("alice", [Alice]), ("bob", [Bob]));

        // Act
        var result = await f.Run("access", "apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Forge.KeysOf("alice").ShouldBe([Alice]);
        f.Forge.KeyTitles("alice").ShouldBe(["alice@laptop"]);
        f.Forge.KeyTitles("bob").ShouldBe(["bob-declared"]);
        result.Output.ShouldContain($"OK alice: ssh key {SshKeys.Fingerprint(Alice)} added", StringComparison.Ordinal);
        var again = await f.Run("access", "plan", declaration);
        again.ShouldNotLeakSecrets();
        again.Output.ShouldNotContain("DRIFT", StringComparison.Ordinal);
        again.Output.ShouldContain("OK: every declared ssh key is present", StringComparison.Ordinal);
        f.Forge.Writes.Count(static w => w.Path.Contains("/keys", StringComparison.Ordinal)).ShouldBe(2);
    }

    [Fact]
    public async Task A_key_is_compared_by_type_and_body_not_by_comment()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddKey("alice", Alice.Split(' ')[0] + " " + Alice.Split(' ')[1] + " renamed-comment");
        f.Forge.AddKey("bob", SshKeys.Make(2).Replace("ssh-ed25519", "ssh-rsa", StringComparison.Ordinal));

        // Act
        var result = await f.Run("access", "verify", ForgejoDeclarations.WithKeys(("alice", [Alice]), ("bob", [Bob])));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldNotContain($"alice: declared ssh key", StringComparison.Ordinal);
        result.Output.ShouldContain($"DRIFT bob: declared ssh key {SshKeys.Fingerprint(Bob)} missing", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_undeclared_key_of_a_declared_person_is_reported_and_never_removed()
    {
        // Arrange
        using var f = new ForgejoFixture();
        var extra = SshKeys.Make(9, "old-phone");
        f.Forge.AddKey("alice", extra);
        var declaration = ForgejoDeclarations.WithKeys(("alice", [Alice]));

        // Act
        var result = await f.Run("access", "apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain($"NOTE alice: live ssh key {SshKeys.Fingerprint(extra)} not declared (left alone: removal is a human decision)", StringComparison.Ordinal);
        f.Forge.KeysOf("alice").ShouldBe([extra, Alice]);
        f.Forge.Writes.ShouldNotContain(static w => w.Method == "DELETE");
        var verification = await f.Run("access", "verify", declaration);
        verification.ShouldNotLeakSecrets();
        verification.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_key_that_another_account_holds_is_refused_and_nothing_is_moved()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddKey("bob", Alice);

        // Act
        var declaration = ForgejoDeclarations.WithKeys(("alice", [Alice]));

        // Assert
        var planned = await f.Run("access", "plan", declaration);
        planned.ShouldNotLeakSecrets();
        planned.Output.ShouldContain("DRIFT alice: declared ssh key", StringComparison.Ordinal);
        var result = await f.Run("access", "apply", declaration);
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2, result.Output);
        result.Output.ShouldContain($"REFUSED alice: ssh key {SshKeys.Fingerprint(Alice)} was refused by Forgejo and nothing was moved", StringComparison.Ordinal);
        result.Output.ShouldContain("HTTP 422", StringComparison.Ordinal);
        f.Forge.KeysOf("bob").ShouldBe([Alice]);
        f.Forge.KeysOf("alice").ShouldBeEmpty();
        f.Forge.Writes.ShouldNotContain(static w => w.Method == "DELETE");
    }

    [Fact]
    public async Task A_first_login_between_runs_is_picked_up_and_keys_need_no_team_membership()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act
        var declaration = ForgejoDeclarations.WithKeys(("carol", [Bob]), ("dave", [Alice]));

        // Assert
        var applied = await f.Run("access", "apply", declaration);
        applied.ShouldNotLeakSecrets();
        applied.ExitCode.ShouldBe(0);
        f.Forge.KeysOf("dave").ShouldBe([Alice]);
        f.Forge.KeysOf("carol").ShouldBeEmpty();
        f.Forge.Accounts.Add("carol");
        var drifted = await f.Run("access", "verify", declaration);
        drifted.ShouldNotLeakSecrets();
        drifted.ExitCode.ShouldBe(1);
        var reapplied = await f.Run("access", "apply", declaration);
        reapplied.ShouldNotLeakSecrets();
        reapplied.ExitCode.ShouldBe(0);
        f.Forge.KeysOf("carol").ShouldBe([Bob]);
    }

    [Fact]
    public async Task A_login_is_matched_without_regard_to_case()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act, Assert
        var uppercaseApply = await f.Run("access", "apply", ForgejoDeclarations.WithKeys(("ALICE", [Alice])));
        uppercaseApply.ShouldNotLeakSecrets();
        uppercaseApply.ExitCode.ShouldBe(0);
        f.Forge.KeysOf("alice").ShouldBe([Alice]);
    }

    [Fact]
    public async Task An_acknowledged_write_that_does_not_take_effect_fails_the_read_back()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.IgnoreWrites = true;

        // Act, Assert
        var unknownUserApply = await f.Run("access", "apply", ForgejoDeclarations.WithKeys(("dave", [Alice])));
        unknownUserApply.ShouldNotLeakSecrets();
        unknownUserApply.ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task A_server_failure_while_adding_stops_the_run_and_a_retry_completes_it()
    {
        // Arrange
        using var f = new ForgejoFixture();
        var declaration = ForgejoDeclarations.WithKeys(("dave", [Alice, Bob]));
        f.Forge.Fail("POST", "dave/keys", HttpStatusCode.InternalServerError);

        // Act
        var first = await f.Run("access", "apply", declaration);

        // Assert
        first.ShouldNotLeakSecrets();
        first.ExitCode.ShouldBe(2);
        first.Output.ShouldContain("HTTP 500", StringComparison.Ordinal);
        var applied = await f.Run("access", "apply", declaration);
        applied.ShouldNotLeakSecrets();
        applied.ExitCode.ShouldBe(0);
        f.Forge.KeysOf("dave").ShouldBe([Alice, Bob]);
    }

    [Fact]
    public async Task A_wrong_token_changes_nothing()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act, Assert
        var wrongTokenApply = await f.Run("access", "apply", ForgejoDeclarations.WithKeys(("dave", [Alice])), token: "wrong-token");
        wrongTokenApply.ShouldNotLeakSecrets();
        wrongTokenApply.ExitCode.ShouldBe(2);
        f.Forge.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_declared_keys_no_key_is_read_or_reported()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act
        var result = await f.Run("access", "plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Output.ShouldNotContain("ssh", StringComparison.Ordinal);
        f.Forge.Requests.ShouldNotContain(static r => r.Path.Contains("/keys", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("not a key at all")]
    [InlineData("command=\\\"id\\\" ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAA")]
    [InlineData("ssh-ed25519 !!!notbase64!!!")]
    [InlineData("ssh-ed25519")]
    [InlineData("rsa-key AAAAC3NzaC1lZDI1NTE5AAAA")]
    [InlineData("ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAA a-comment-that-is-far-too-long-to-be-a-title-a-comment-that-is-far-too-long-to-be-a-title-a-comment-that-is-far-too-long-to-be-a-title-a-comment-that-is-far-too-long")]
    [InlineData(" ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAA")]
    [InlineData("ssh-ed$25519 AAAAC3NzaC1lZDI1NTE5AAAA")]
    [InlineData("ssh-ed25519 ====")]
    public async Task An_invalid_key_never_reads_the_credential_or_starts_the_transport(string key)
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act, Assert
        var shortKeyPlan = await f.Run("access", "plan", ForgejoDeclarations.WithKeys(("alice", [key])));
        shortKeyPlan.ShouldNotLeakSecrets();
        shortKeyPlan.ExitCode.ShouldBe(2);
        f.SecretReads.ShouldBe(0);
        f.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task A_person_or_key_declared_twice_or_without_keys_is_invalid()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act, Assert
        foreach (var declaration in new[]
        {
            ForgejoDeclarations.WithKeys(("alice", [Alice]), ("ALICE", [Bob])),
            ForgejoDeclarations.WithKeys(("alice", [Alice]), ("bob", [Alice.Split(' ')[0] + " " + Alice.Split(' ')[1] + " other"])),
            ForgejoDeclarations.WithKeys(("alice", [Alice, Alice])),
            ForgejoDeclarations.WithKeys(("alice", [])),
            ForgejoDeclarations.WithKeys(),
            ForgejoFixture.Declaration + "\n  keys: []\n",
            ForgejoFixture.Declaration + "\n  keys:\n    - login: alice\n      publicKeys:\n        - \"" + Alice + "\"\n      extra: 1\n"
        })
        {
            var planned = await f.Run("access", "plan", declaration);
            planned.ShouldNotLeakSecrets();
            planned.ExitCode.ShouldBe(2);
        }

        f.Transports.ShouldBe(0);
    }

    [Theory]
    [InlineData("ecdsa-sha2-nistp256")]
    [InlineData("sk-ssh-ed25519@openssh.com")]
    [InlineData("ssh-rsa")]
    public async Task Every_common_public_key_type_is_accepted(string type)
    {
        // Arrange
        using var f = new ForgejoFixture();
        var key = type + " " + Bob.Split(' ')[1];

        // Act
        var result = await f.Run("access", "apply", ForgejoDeclarations.WithKeys(("dave", [key])));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Forge.KeysOf("dave").ShouldBe([key]);
    }

    [Fact]
    public async Task A_live_key_that_cannot_be_read_is_reported_without_failing()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.AddKey("dave", "garbage");
        f.Forge.AddKey("dave", "ssh-ed25519 !!!not-base64!!!");

        // Act
        var result = await f.Run("access", "verify", ForgejoDeclarations.WithKeys(("dave", [Alice])));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("NOTE dave: live ssh key unreadable not declared", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_key_longer_than_any_real_public_key_is_invalid()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act, Assert
        var longKeyPlan = await f.Run("access", "plan", ForgejoDeclarations.WithKeys(("alice", ["ssh-ed25519 " + new string('A', 4200)])));
        longKeyPlan.ShouldNotLeakSecrets();
        longKeyPlan.ExitCode.ShouldBe(2);
        f.Transports.ShouldBe(0);
    }
}
