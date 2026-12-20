namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the public command with both API sessions and independent authoritative readers.</summary>
public sealed class DnsTransferFlowTests
{
    [Theory]
    [InlineData("verify")]
    [InlineData("apply")]
    public async Task A_healthy_pair_with_sticky_notify_warning_verifies_without_any_configuration_writes(string mode)
    {
        // Arrange
        using var f = new DnsTransferFlowFixture();
        f.Login();
        f.Snapshot(staleNotify: true);
        f.Snapshot(staleNotify: true);
        f.Logout();

        // Act
        var (exit, report, _) = await f.Invoke(mode);

        // Assert
        exit.ShouldBe(0);
        report["changed"]!.GetValue<bool>().ShouldBeFalse();
        report["notify_warnings"]!.GetValue<int>().ShouldBe(1);
        f.SecondaryRequests.ShouldNotContain("/api/zones/resync");
        f.SecondaryRequests[^1].ShouldBe("/api/user/logout");
    }

    [Theory]
    [InlineData("SOA")]
    [InlineData("A")]
    public async Task A_control_plane_match_with_a_different_secondary_serial_or_data_fails_readonly(string type)
    {
        // Arrange
        using var f = new DnsTransferFlowFixture { WrongData = type };
        f.Login();
        f.Snapshot();
        f.Snapshot();
        f.Logout();

        // Act
        var (exit, report, _) = await f.Invoke("verify");

        // Assert
        exit.ShouldBe(1);
        report["authoritative_zones_pending"]!.GetValue<int>().ShouldBe(1);
        f.SecondaryRequests.ShouldNotContain("/api/zones/resync");
    }

    [Theory]
    [InlineData("A")]
    [InlineData("SOA")]
    public async Task Apply_refreshes_the_owned_copy_once_and_waits_for_matching_wire_data(string type)
    {
        // Arrange
        using var f = new DnsTransferFlowFixture { WrongData = type, RecoverAfterResync = true };
        f.Login();
        f.Snapshot();
        f.Snapshot();
        f.Resync();
        f.Snapshot();
        f.Logout();

        // Act
        var (exit, report, _) = await f.Invoke("apply");

        // Assert
        exit.ShouldBe(0);
        report["verified"]!.GetValue<bool>().ShouldBeTrue();
        report["changed"]!.GetValue<bool>().ShouldBeTrue();
        report["authoritative_zones_pending"]!.GetValue<int>().ShouldBe(0);
        f.SecondaryRequests.Count(x => x == "/api/zones/resync").ShouldBe(1);
        f.PrimaryRequests.ShouldNotContain("/api/zones/options/set");
    }

    [Fact]
    public async Task Incorrect_upstream_is_reported_even_when_previous_zone_data_still_matches()
    {
        // Arrange
        using var f = new DnsTransferFlowFixture();
        f.Login();
        f.Snapshot(wrongSource: true);
        f.Logout();

        // Act
        var (exit, report, _) = await f.Invoke("verify");

        // Assert
        exit.ShouldBe(1);
        report["secondary_settings_drift"]!.GetValue<int>().ShouldBe(1);
        f.PrimaryRequests.ShouldNotContain("/api/settings/set");
    }

    [Fact]
    public async Task Apply_repairs_an_incorrect_source_and_verifies_the_new_native_settings()
    {
        // Arrange
        using var f = new DnsTransferFlowFixture();
        f.Login();
        f.Snapshot(wrongSource: true);
        f.MatchingKeys();
        f.InstallSecondary();
        f.Snapshot();
        f.Logout();

        // Act
        var (exit, report, _) = await f.Invoke("apply");

        // Assert
        exit.ShouldBe(0);
        report["changed"]!.GetValue<bool>().ShouldBeTrue();
        f.SecondaryRequests.ShouldContain("/api/zones/options/set");
    }

    [Fact]
    public async Task A_foreign_secondary_zone_refuses_apply_before_mutating_either_key_store()
    {
        // Arrange
        using var f = new DnsTransferFlowFixture();
        f.Login();
        f.Snapshot(wrongRole: true);
        f.Logout();

        // Act
        var (exit, report, _) = await f.Invoke("apply");

        // Assert
        exit.ShouldBe(1);
        report["blocked_zones"]!.GetValue<int>().ShouldBe(1);
        f.PrimaryRequests.ShouldNotContain("/api/settings/set");
        f.SecondaryRequests.ShouldNotContain("/api/zones/options/set");
    }

    [Fact]
    public async Task A_secondary_login_refusal_closes_the_primary_without_writing_or_leaking_native_material()
    {
        // Arrange
        using var f = new DnsTransferFlowFixture { BadSecondaryCredential = true };
        f.Login();
        f.Logout(both: false);

        // Act
        var (exit, report, error) = await f.Invoke("apply");

        // Assert
        exit.ShouldBe(2);
        report.Count.ShouldBe(0);
        error.ShouldNotContain("first-session", StringComparison.Ordinal);
        error.ShouldNotContain("second-session", StringComparison.Ordinal);
        f.PrimaryRequests.ShouldBe(["/api/user/login", "/api/user/logout"]);
    }

    [Theory]
    [InlineData("lookup")]
    [InlineData("duplicate")]
    [InlineData("password")]
    [InlineData("declaration")]
    public async Task Invalid_or_unavailable_controller_inputs_never_open_a_session(string input)
    {
        // Arrange
        using var f = new DnsTransferFlowFixture { DisableDig = input == "lookup" };
        if (input == "declaration")
        {
            f.InvalidateInventory();
        }

        if (input is "duplicate" or "password")
        {
            f.PrimaryPassword = input == "duplicate" ? "second" : null;
        }

        // Act
        var (exit, _, _) = await f.Invoke("apply");

        // Assert
        exit.ShouldBe(2);
        f.PrimaryRequests.ShouldBeEmpty();
        f.SecondaryRequests.ShouldBeEmpty();
    }
}
