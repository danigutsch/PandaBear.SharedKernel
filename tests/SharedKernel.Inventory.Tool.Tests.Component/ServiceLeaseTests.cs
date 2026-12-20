using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the actual guest pipe lifetime on success, reservation contention and retry.</summary>
public sealed class ServiceLeaseTests
{
    [LinuxFact]
    public async Task Missing_previously_accepted_database_cannot_be_reinitialized_from_an_empty_directory()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Join(root.Path, "layout.store"), "postgres:" + root.Path, token);
        const string exercise = GuestRecoveryInterlock.Leases + "\n" + """
            docker=/bin/true; project=site; state=$1; active=accepted
            is_empty() { return 0; }
            reserve_databases store postgres "$1" repos
            """;

        // Act
        var result = await new SystemProcessRunner().Run(ServiceGuest.Script(exercise, root.Path), null, token);

        // Assert
        result.ExitCode.ShouldBe(75);
    }

    [LinuxTheory]
    [SupportedOSPlatform("linux")]
    [InlineData("site-operation-fixture", 75)]
    [InlineData("service-recovery-123", 0)]
    public async Task Held_names_refuse_a_second_owner_and_close_with_the_native_transaction(string second, int exit)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var docker = Path.Join(root.Path, "container-runtime");
        const string fixture = """
            #!/bin/sh
            set -eu
            [ "$1" = run ] && [ "$3" = --name ]
            mkdir "$RECEIPTS/$4" || exit 125
            trap 'rmdir "$RECEIPTS/$4"' EXIT
            echo acquired
            cat >/dev/null
            """;
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(docker, fixture, token);
        File.SetUnixFileMode(docker, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        const string exercise = GuestRecoveryInterlock.Leases + "\n" + """
            docker=$1; RECEIPTS=$2; export RECEIPTS; helper=fixture
            prepare_leases
            take_lease site-operation-fixture
            take_lease "$3"
            [ -d "$RECEIPTS/site-operation-fixture" ] && [ -d "$RECEIPTS/$3" ]
            """;

        var runner = new SystemProcessRunner();

        // Act
        var result = await runner.Run(ServiceGuest.Script(exercise, docker, root.Path, second), null, token);

        // Assert
        result.ExitCode.ShouldBe(exit);
        Directory.GetDirectories(root.Path).ShouldBeEmpty();
        var retry = await runner.Run(ServiceGuest.Script(exercise, docker, root.Path, "service-recovery-123"), null, token);
        retry.ExitCode.ShouldBe(0);
        Directory.GetDirectories(root.Path).ShouldBeEmpty();
    }
}
