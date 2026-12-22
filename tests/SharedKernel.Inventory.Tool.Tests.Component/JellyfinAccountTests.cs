using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the ordinary accounts: creation, password and policy convergence, disabling of strangers without deleting them, and the untouched administrator.</summary>
public sealed class JellyfinAccountTests
{
    [Fact]
    public async Task A_missing_account_is_created_and_its_policy_converged_in_the_same_apply()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Users.RemoveAll(static user => user.Name == "bob");

        // Act
        var plan = await f.Run("plan");

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldNotHaveWrittenUnlessApplying();
        plan.Output.ShouldContain("PENDING user bob: missing, declared", StringComparison.Ordinal);
        var result = await f.Run("apply");
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        var bob = f.Server.User("bob");
        bob.Password.ShouldBe(JellyfinFixture.BobPassword);
        bob.Policy["LoginAttemptsBeforeLockout"]!.GetValue<int>().ShouldBe(5);
        bob.Policy["IsAdministrator"]!.GetValue<bool>().ShouldBeFalse();
    }

    [Fact]
    public async Task A_password_that_no_longer_authenticates_is_reset_and_the_policy_members_it_does_not_manage_survive()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        var alice = f.Server.User("alice");
        alice.Password = "changed-elsewhere";
        alice.Policy["LoginAttemptsBeforeLockout"] = 3;

        // Act
        var plan = await f.Run("plan");

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldNotHaveWrittenUnlessApplying();
        plan.Output.ShouldContain("user alice: the declared password does not authenticate", StringComparison.Ordinal);
        plan.Output.ShouldContain("user alice: locks out after 3 failed sign-ins, declared 5", StringComparison.Ordinal);
        var result = await f.Run("apply");
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        alice.Password.ShouldBe(JellyfinFixture.AlicePassword);
        alice.Policy["LoginAttemptsBeforeLockout"]!.GetValue<int>().ShouldBe(5);
        alice.Policy["EnableAllFolders"]!.GetValue<bool>().ShouldBeFalse();
        alice.Policy["EnableRemoteAccess"]!.GetValue<bool>().ShouldBeTrue();
    }

    [Fact]
    public async Task Administrator_rights_and_a_disabled_account_are_drift_that_apply_corrects()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        var bob = f.Server.User("bob");
        bob.Policy["IsAdministrator"] = true;
        bob.Policy["LoginAttemptsBeforeLockout"] = -1;

        // Act
        var plan = await f.Run("verify");

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldNotHaveWrittenUnlessApplying();
        plan.ExitCode.ShouldBe(1);
        plan.Output.ShouldContain("user bob: has server administrator rights", StringComparison.Ordinal);
        var applied = await f.Run("apply");
        applied.ShouldNotLeakSecrets();
        applied.ShouldNotHaveWrittenUnlessApplying();
        applied.ExitCode.ShouldBe(0);
        bob.Policy["IsAdministrator"]!.GetValue<bool>().ShouldBeFalse();

        f.Server.User("alice").Policy["IsDisabled"] = true;
        var disabled = await f.Run("plan");
        disabled.ShouldNotLeakSecrets();
        disabled.ShouldNotHaveWrittenUnlessApplying();
        disabled.Output.ShouldContain("user alice: disabled, declared", StringComparison.Ordinal);
        var reapplied = await f.Run("apply");
        reapplied.ShouldNotLeakSecrets();
        reapplied.ShouldNotHaveWrittenUnlessApplying();
        reapplied.ExitCode.ShouldBe(0);
        f.Server.User("alice").Policy["IsDisabled"]!.GetValue<bool>().ShouldBeFalse();
    }

    [Fact]
    public async Task An_enabled_stranger_is_disabled_never_deleted_and_keeps_the_rest_of_its_policy()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        var stranger = f.Server.Add("stranger", "stranger-secret-value", lockout: 9);

        // Act
        var plan = await f.Run("plan");

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldNotHaveWrittenUnlessApplying();
        plan.Output.ShouldContain("user stranger: enabled but not declared, to be disabled", StringComparison.Ordinal);
        var applied = await f.Run("apply");
        applied.ShouldNotLeakSecrets();
        applied.ShouldNotHaveWrittenUnlessApplying();
        applied.ExitCode.ShouldBe(0);
        stranger.Policy["IsDisabled"]!.GetValue<bool>().ShouldBeTrue();
        stranger.Policy["LoginAttemptsBeforeLockout"]!.GetValue<int>().ShouldBe(9);
        f.Server.Users.ShouldContain(stranger);
        f.Server.Requests.Select(static request => request.Method).ShouldNotContain("DELETE");
        var replanned = await f.Run("plan");
        replanned.ShouldNotLeakSecrets();
        replanned.ShouldNotHaveWrittenUnlessApplying();
        replanned.Output.ReplaceLineEndings("\n").ShouldBe("No changes.\n");
    }

    [Fact]
    public async Task A_stranger_is_left_alone_when_the_declaration_does_not_ask_for_it_to_be_disabled()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        var stranger = f.Server.Add("stranger", "stranger-secret-value");

        // Act
        var data = JellyfinFixture.Declaration.Replace("disableUnlisted: true", "disableUnlisted: false", StringComparison.Ordinal);
        var applied = await f.Run("apply", data);

        // Assert
        applied.ShouldNotLeakSecrets();
        applied.ShouldNotHaveWrittenUnlessApplying();
        applied.ExitCode.ShouldBe(0);
        stranger.Policy["IsDisabled"]!.GetValue<bool>().ShouldBeFalse();
    }

    [Fact]
    public async Task The_administrator_is_never_judged_even_though_it_is_not_in_the_list_of_accounts()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        var admin = f.Server.User("keeper");
        admin.Policy["LoginAttemptsBeforeLockout"] = -1;

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        admin.Policy["IsDisabled"]!.GetValue<bool>().ShouldBeFalse();
        admin.Policy["IsAdministrator"]!.GetValue<bool>().ShouldBeTrue();
        admin.Policy["LoginAttemptsBeforeLockout"]!.GetValue<int>().ShouldBe(-1);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Account_names_match_without_regard_to_case_and_a_disabled_stranger_is_not_drift()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.User("alice").Name = "ALICE";
        f.Server.Add("former", "former-secret-value", disabled: true);

        // Act
        var result = await f.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Fact]
    public async Task A_user_without_a_policy_is_treated_as_having_the_defaults()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.User("bob").Policy = new JsonObject();

        // Act
        var result = await f.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.Output.ShouldContain("user bob: locks out after absent failed sign-ins, declared 5", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_listed_user_without_an_identifier_is_malformed()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Garbage = """[{"Name":"alice","Policy":{}},{"Name":"bob"}]""";
        f.Server.GarbagePath = "/Users";

        // Act
        var result = await f.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("A user has no id.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_account_the_server_acknowledged_but_never_listed_fails_the_apply()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Users.RemoveAll(static user => user.Name == "bob");
        f.Server.IgnoreWrites = true;

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("did not list the account it created", StringComparison.Ordinal);
    }
}
