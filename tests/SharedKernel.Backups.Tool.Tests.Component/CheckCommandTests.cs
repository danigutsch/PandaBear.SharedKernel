namespace SharedKernel.Backups.Tool.Tests.Component;

/// <summary>Tests the output and the exit codes of the checks.</summary>
[Trait(TestTraitNames.CapabilityName, "BackupsCommands")]
public sealed class CheckCommandTests
{
    [LinuxFact]
    public async Task A_current_backup_succeeds()
    {
        // Arrange
        using BackupsHarness harness = new();

        // Act
        var run = await harness.Run("status");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldStartWith("passed   home  The snapshot is current.", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_stale_backup_fails_with_exit_code_1()
    {
        // Arrange
        using BackupsHarness harness = new(ageDays: 9);

        // Act
        var run = await harness.Run("status");

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldStartWith("failed   home", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_refused_check_ends_with_exit_code_2()
    {
        // Arrange
        using BackupsHarness harness = new();

        // Act
        var run = await harness.Run("status", "--fleet");

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Output.ShouldStartWith("refused  fleet", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_restore_proof_reports_every_declared_file()
    {
        // Arrange
        using BackupsHarness harness = new();

        // Act
        var run = await harness.Run("restore-proof", "home", "--snapshot", new string('a', 64));

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("passed   kept.txt  The file was restored.", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_restore_proof_into_a_target_prints_the_directory_that_stays()
    {
        // Arrange
        using BackupsHarness harness = new();
        using TemporaryDirectory outside = new();
        var target = Path.Join(IO.FilePaths.ResolveLinks(outside.Path), "restored");

        // Act
        var run = await harness.Run("restore-proof", "home", "--target", target);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldStartWith($"kept     {target}  The directory holds restored files, also secrets. Delete it when you are done.", StringComparison.Ordinal);
        Path.Join(target, "kept.txt").ShouldExistAsFile();
    }

    [LinuxFact]
    public async Task A_restore_proof_that_keeps_its_files_prints_their_directory()
    {
        // Arrange
        using BackupsHarness harness = new();

        // Act
        var run = await harness.Run("restore-proof", "home", "--keep");

        // Assert
        run.ShouldSucceed();
        var directory = Directory.GetDirectories(harness.Temporary, "restore-proof-*").ShouldHaveSingleItem();
        run.Output.ShouldStartWith($"kept     {directory}  ", StringComparison.Ordinal);
        Path.Join(directory, "kept.txt").ShouldExistAsFile();
    }

    [LinuxTheory]
    [InlineData("--target", "/restored", "--keep")]
    [InlineData("--target", "restored")]
    [InlineData("--target", "")]
    public async Task An_unsuitable_place_for_the_restored_files_is_refused(params string[] options)
    {
        // Arrange
        using BackupsHarness harness = new();

        // Act
        var run = await harness.Run(["restore-proof", "home", .. options]);

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Output.ShouldContain("refused  home", StringComparison.Ordinal);
        harness.Runner.Runs.Any(static process => process.Arguments.Contains("restore")).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task A_restore_proof_of_an_undeclared_machine_is_refused()
    {
        // Arrange
        using BackupsHarness harness = new();

        // Act
        var run = await harness.Run("restore-proof", "laptop", "--fleet");

        // Assert
        run.ExitCode.ShouldBe(2);
        harness.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task An_invalid_configuration_is_reported_with_exit_code_2()
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteConfiguration("""{ "version": 3 }""");

        // Act
        var run = await harness.Run("status");

        // Assert
        run.ShouldFail(2, "$.version must be 1.");
    }

    [LinuxFact]
    public async Task A_canceled_check_does_not_look_like_a_stale_backup()
    {
        // Arrange
        using BackupsHarness harness = new();
        using CancellationTokenSource cancellation = new();
        await cancellation.CancelAsync();

        // Act
        var run = await harness.Run(cancellation.Token, "status");

        // Assert
        run.ShouldFail(2, "canceled");
    }
}
