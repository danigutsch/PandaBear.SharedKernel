using SharedKernel.Backups.Restic;

namespace SharedKernel.Backups.Tool.Tests.Component;

/// <summary>Tests the commands of the scheduled task without a Task Scheduler.</summary>
[Trait(TestTraitNames.CapabilityName, "BackupsCommands")]
public sealed class TaskCommandTests
{
    private static readonly string Configuration = $$"""
        { "version": 1, "windowsTask": { "name": "Example backup", "source": "Example.Backup", "directory": "C:\\Tools\\Backup",
          "workerSha256": "{{new string('a', 64)}}", "resticSha256": "{{new string('b', 64)}}", "repository": "https://backup.example.invalid/laptop/files",
          "account": "laptop", "credentialFile": "C:\\Users\\example\\restic.env", "root": "C:\\Users\\example" } }
        """;

    [Theory]
    [InlineData("plan", "Passed", 0, "passed ")]
    [InlineData("plan", "Pending", 1, "pending")]
    [InlineData("apply", "Refused", 2, "refused")]
    public async Task The_result_decides_the_exit_code(string command, string verdict, int exitCode, string label)
    {
        // Arrange
        using BackupsHarness harness = new() { TaskVerdict = Enum.Parse<BackupVerdict>(verdict) };
        harness.WriteConfiguration(Configuration);

        // Act
        var run = await harness.Run("task", command, "--worker", "worker.exe");

        // Assert
        run.ExitCode.ShouldBe(exitCode);
        run.Output.ShouldStartWith(label + "  Example backup  The result.", StringComparison.Ordinal);
        var request = harness.TaskRequests.ShouldHaveSingleItem();
        request.IsApply.ShouldBe(command == "apply");
        request.Files.Worker.ShouldBe(Path.Join(harness.Root, "worker.exe"));
        request.Files.Restic.ShouldBeNull();
    }

    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task Paths_below_the_profile_folder_of_the_caller_are_absolute(string command)
    {
        // Arrange
        using BackupsHarness harness = new() { CallerHome = @"D:\Profiles\person" };
        harness.WriteConfiguration(Configuration.Replace(@"C:\\Users\\example", "~", StringComparison.Ordinal));

        // Act
        var run = await harness.Run("task", command);

        // Assert
        run.ShouldSucceed();
        var declaration = harness.TaskRequests.ShouldHaveSingleItem().Declaration;
        declaration.CredentialFile.ShouldBe(@"D:\Profiles\person\restic.env");
        declaration.Root.ShouldBe(@"D:\Profiles\person");
    }

    [Fact]
    public void The_worker_of_the_tool_is_found_only_when_the_build_has_one()
    {
        // Arrange
        using TemporaryDirectory directory = new();
        var worker = Path.Join(directory.Path, "worker", "SharedKernel.Backups.Worker.exe");

        // Act
        var missing = BackupsCommandLine.FindWorker(directory.Path);
        Directory.CreateDirectory(Path.GetDirectoryName(worker)!);
        File.WriteAllText(worker, "worker");
        var found = BackupsCommandLine.FindWorker(directory.Path);

        // Assert
        missing.ShouldBeNull();
        found.ShouldBe(worker);
    }

    [Fact]
    public async Task A_configuration_without_the_section_is_refused()
    {
        // Arrange
        using BackupsHarness harness = new();

        // Act
        var run = await harness.Run("task", "plan");

        // Assert
        run.ShouldFail(2, "no windowsTask section");
        harness.TaskRequests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(typeof(NotSupportedException))]
    [InlineData(typeof(ArgumentException))]
    public async Task Access_rules_that_cannot_be_read_are_a_refusal(Type type)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(type);
        using BackupsHarness harness = new() { TaskFailure = (Exception)Activator.CreateInstance(type, "unreadable access rules")! };
        harness.WriteConfiguration(Configuration);

        // Act
        var run = await harness.Run("task", "plan");

        // Assert
        run.ShouldFail(2, "unreadable access rules");
    }

    [LinuxFact]
    public async Task The_task_commands_are_refused_on_another_platform()
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteConfiguration(Configuration);
        var configuration = await BackupsConfiguration.Read(harness.Root, TestContext.Current.CancellationToken);

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await new BackupsCommandLine().RunTask(configuration.WindowsTask!, new WindowsTaskFiles(null, null, null), false, TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldBe("This command needs Windows.");
    }
}
