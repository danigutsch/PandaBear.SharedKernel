namespace SharedKernel.Backups.Tool.Tests.Component;

/// <summary>Tests the output and the exit codes of the commands of the catalog.</summary>
[Trait(TestTraitNames.CapabilityName, "BackupsCommands")]
public sealed class CatalogCommandTests
{
    [LinuxFact]
    public async Task A_catalog_that_agrees_succeeds()
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteCatalog("~/kept.txt");

        // Act
        var run = await harness.Run("catalog", "check");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe("passed   catalog  The catalog agrees with the declared backups.\n");
        harness.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task Every_problem_is_listed_with_exit_code_1()
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteCatalog("/srv/notes");

        // Act
        var run = await harness.Run("catalog", "check");

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldBe(
            "failed   linux/My notes  No backup of the platform has a root that holds the path.\n"
            + "failed   home  The proof kept.txt is in no backup entry of the platform linux.\n");
    }

    [LinuxFact]
    public async Task A_missing_catalog_is_refused_with_exit_code_2()
    {
        // Arrange
        using BackupsHarness harness = new();

        // Act
        var run = await harness.Run("catalog", "check");

        // Assert
        run.ShouldFail(2, ".config/sharedkernel-backup-catalog.json does not exist.");
    }

    [Fact]
    public async Task An_entry_is_printed()
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteCatalog("~/kept.txt");

        // Act
        var run = await harness.Run("catalog", "show", "linux", "My notes");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe("name: My notes\nplatform: linux\npath: ~/kept.txt\nsource: backup\nrecovery: restore it\n");
    }

    [Fact]
    public async Task An_unknown_entry_is_refused_with_exit_code_2()
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteCatalog("~/kept.txt");

        // Act
        var run = await harness.Run("catalog", "show", "windows", "My notes");

        // Assert
        run.ShouldFail(2, "has no entry My notes for windows.");
    }
}
