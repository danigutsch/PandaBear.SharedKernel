using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the guest observations that decide whether a database may be recovered into, and which database is blocked.</summary>
public sealed class GuestRecoveryInterlockTests
{
    private static readonly PostgresService Primary = new("store", "host", "/srv/test/store", "app_db", "db-pass", "vault.sops.yaml#db");
    private static readonly PostgresService Other = new("second", "host", "/srv/test/second", "other_db", "db-pass", "vault.sops.yaml#db");

    [Fact]
    public async Task A_database_whose_probe_passes_is_not_blocked_and_is_probed_by_container_and_name()
    {
        // Arrange
        var observer = ScriptedProcessRunner.Returning(new ProcessOutput(0, "allowed", string.Empty));

        // Act
        var blocked = await GuestRecoveryInterlock.BlockedDatabase([Primary], new Dictionary<string, string> { ["store"] = "container-1" }, observer, TestContext.Current.CancellationToken);

        // Assert
        blocked.ShouldBeNull();
        var run = observer.Runs.ShouldHaveSingleItem();
        run.FileName.ShouldBe("/bin/sh");
        run.Arguments.Count.ShouldBe(6);
        run.Arguments[0].ShouldBe("-eu");
        run.Arguments[1].ShouldBe("-c");
        run.Arguments[2].ShouldEndWith("docker=/usr/bin/docker; database_clear \"$1\" \"$2\"", StringComparison.Ordinal);
        run.Arguments[3].ShouldBe("recovery-status");
        run.Arguments[4].ShouldBe("container-1");
        run.Arguments[5].ShouldBe("app_db");
    }

    [Fact]
    public async Task A_failed_probe_names_the_first_blocked_database_and_stops_there()
    {
        // Arrange
        var observer = ScriptedProcessRunner.Returning(new ProcessOutput(1, string.Empty, string.Empty));
        var members = new Dictionary<string, string> { ["store"] = "container-1", ["second"] = "container-2" };

        // Act
        var blocked = await GuestRecoveryInterlock.BlockedDatabase([Primary, Other], members, observer, TestContext.Current.CancellationToken);

        // Assert
        blocked.ShouldBe("store");
        observer.Runs.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_database_without_a_running_container_is_not_probed_and_the_next_one_is()
    {
        // Arrange
        var observer = ScriptedProcessRunner.Returning(new ProcessOutput(0, "allowed", string.Empty));

        // Act
        var blocked = await GuestRecoveryInterlock.BlockedDatabase([Primary, Other], new Dictionary<string, string> { ["second"] = "container-2" }, observer, TestContext.Current.CancellationToken);

        // Assert
        blocked.ShouldBeNull();
        observer.Runs.ShouldHaveSingleItem().Arguments[4].ShouldBe("container-2");
    }

    [Fact]
    public async Task A_declared_replica_is_checked_for_its_system_identifier_before_the_database_probe()
    {
        // Arrange
        var observer = ScriptedProcessRunner.Returning(new ProcessOutput(0, "ok", string.Empty));
        var replicas = new Dictionary<string, string> { ["store"] = "12345" };

        // Act
        var blocked = await GuestRecoveryInterlock.BlockedDatabase([Primary], new Dictionary<string, string> { ["store"] = "container-1" }, observer, TestContext.Current.CancellationToken, replicas);

        // Assert
        blocked.ShouldBeNull();
        observer.Runs.Count.ShouldBe(2);
        observer.Runs[0].Arguments.ShouldBe(["-eu", "-c", observer.Runs[0].Arguments[2], "replica-status", "container-1", "12345"]);
        observer.Runs[0].Arguments[2].ShouldEndWith("docker=/usr/bin/docker; standby_running \"$1\" \"$2\"", StringComparison.Ordinal);
        observer.Runs[1].Arguments[3].ShouldBe("recovery-status");
    }

    [Fact]
    public async Task A_replica_that_is_not_the_declared_standby_blocks_the_database_without_the_second_probe()
    {
        // Arrange
        var observer = ScriptedProcessRunner.Returning(new ProcessOutput(1, string.Empty, string.Empty));
        var replicas = new Dictionary<string, string> { ["store"] = "12345" };

        // Act
        var blocked = await GuestRecoveryInterlock.BlockedDatabase([Primary], new Dictionary<string, string> { ["store"] = "container-1" }, observer, TestContext.Current.CancellationToken, replicas);

        // Assert
        blocked.ShouldBe("store");
        observer.Runs.ShouldHaveSingleItem().Arguments[3].ShouldBe("replica-status");
    }

    [Fact]
    public async Task A_replica_declared_for_another_database_does_not_add_a_check()
    {
        // Arrange
        var observer = ScriptedProcessRunner.Returning(new ProcessOutput(0, "ok", string.Empty));
        var replicas = new Dictionary<string, string> { ["second"] = "12345" };

        // Act
        await GuestRecoveryInterlock.BlockedDatabase([Primary], new Dictionary<string, string> { ["store"] = "container-1" }, observer, TestContext.Current.CancellationToken, replicas);

        // Assert
        observer.Runs.ShouldHaveSingleItem().Arguments[3].ShouldBe("recovery-status");
    }
}
