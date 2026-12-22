namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a second-factor reset deletes only the devices of one declared person, only with an acknowledgement, and refuses what it cannot be sure of.</summary>
public sealed class AuthentikPeopleMfaResetTests
{
    [Fact]
    public async Task A_dry_run_lists_the_devices_and_deletes_nothing()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.AddDevice("totp", "alice", "phone");
        f.Server.AddDevice("static", "alice", "paper-codes", codes: [FakePeopleAuthentik.Code]);

        // Act
        var result = await f.Run("mfa-reset", extra: ["--person", "alice"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("DRY-RUN alice: WOULD delete 2 device(s)", StringComparison.Ordinal);
        result.Output.ShouldContain("WARN alice: this also deletes their paper-code device", StringComparison.Ordinal);
        result.Output.ShouldContain("WARN alice: a admins member is left with no second factor", StringComparison.Ordinal);
        result.Output.ShouldContain("Nothing was changed", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
        f.Server.DevicesOf("alice").Length.ShouldBe(2);
    }

    [Fact]
    public async Task An_acknowledged_reset_deletes_every_device_of_that_person_and_nobody_elses_then_reads_back()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.AddDevice("totp", "alice", "phone");
        f.Server.AddDevice("webauthn", "alice", "key");
        f.Server.AddDevice("totp", "bob", "bobs-phone");

        // Act
        var result = await f.Run("mfa-reset", extra: ["--person", "alice", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK alice: deleted", StringComparison.Ordinal);
        result.Output.ShouldContain("OK alice: reset done", StringComparison.Ordinal);
        f.Server.DevicesOf("alice").ShouldBeEmpty();
        f.Server.DevicesOf("bob").Length.ShouldBe(1);
    }

    [Fact]
    public async Task A_person_without_devices_has_nothing_to_delete()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();

        // Act
        var result = await f.Run("mfa-reset", extra: ["--person", "bob", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("no authenticator devices, nothing to delete", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_device_class_refuses_the_whole_reset_even_with_an_acknowledgement()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.AddDevice("totp", "bob", "phone");
        f.Server.AddDevice("hologram", "bob", "future", modelName: "authentik_stages_authenticator_hologram.hologramdevice");

        // Act
        var result = await f.Run("mfa-reset", extra: ["--person", "bob", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("WARN bob: unknown authenticator class authentik_stages_authenticator_hologram.hologramdevice", StringComparison.Ordinal);
        result.Output.ShouldContain("refusing to reset while a device of an unknown class exists", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_account_that_is_not_declared_never_loses_its_devices()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.AddDevice("totp", "root");

        // Act
        var result = await f.Run("mfa-reset", extra: ["--person", "root", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("not declared, refusing", StringComparison.Ordinal);
        f.Server.DevicesOf("root").Length.ShouldBe(1);
    }

    [Fact]
    public async Task A_declared_person_without_an_account_is_refused()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();

        // Act
        var result = await f.Run("mfa-reset", extra: ["--person", "alice", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("declared but not in Authentik", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_device_that_is_not_confirmed_to_belong_to_the_person_is_never_deleted()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.AddDevice("totp", "alice");
        f.Server.WrongOwner = true;

        // Act
        var result = await f.Run("mfa-reset", extra: ["--person", "alice", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        f.Server.Writes.ShouldBeEmpty();
        f.Server.DevicesOf("alice").Length.ShouldBe(1);
    }

    [Fact]
    public async Task A_delete_that_did_not_take_effect_is_caught_by_the_read_back()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.AddDevice("totp", "bob");
        f.Server.IgnoreDeletes = true;

        // Act
        var result = await f.Run("mfa-reset", extra: ["--person", "bob", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL bob: 1 device(s) remain after the reset", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_read_back_goes_to_standard_error_and_the_deletions_stay_on_standard_output()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.AddDevice("totp", "bob");
        f.Server.IgnoreDeletes = true;

        // Act
        var result = await f.RunStreams("mfa-reset", extra: ["--person", "bob", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldBe("FAIL bob: 1 device(s) remain after the reset\n");
        result.Output.ShouldContain("OK bob: deleted", StringComparison.Ordinal);
        result.Output.ShouldNotContain("FAIL", StringComparison.Ordinal);
    }
}
