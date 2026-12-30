using SharedKernel.Backups.Restic;

namespace SharedKernel.Backups.Tool.Tests.Component;

/// <summary>Tests the commands of the credential file without Windows.</summary>
[Trait(TestTraitNames.CapabilityName, "BackupsCommands")]
public sealed class CredentialsCommandTests
{
    private static readonly string Configuration = $$"""
        { "version": 1, "windowsTask": { "name": "Example backup", "source": "Example.Backup", "directory": "C:\\Tools\\Backup",
          "workerSha256": "{{new string('a', 64)}}", "resticSha256": "{{new string('b', 64)}}", "repository": "https://backup.example.invalid/laptop/files",
          "account": "laptop", "credentialFile": "C:\\Users\\example\\restic.env", "root": "C:\\Users\\example",
          "vault": { "distribution": "Example Linux", "program": "~/bin/vault", "accountPasswordItem": "account item", "repositoryPasswordItem": "repository item" } } }
        """;

    [Theory]
    [InlineData("plan", "Passed", 0, "passed ")]
    [InlineData("plan", "Pending", 1, "pending")]
    [InlineData("apply", "Passed", 0, "passed ")]
    public async Task The_result_decides_the_exit_code(string command, string verdict, int exitCode, string label)
    {
        // Arrange
        using BackupsHarness harness = new() { TaskVerdict = Enum.Parse<BackupVerdict>(verdict) };
        harness.WriteConfiguration(Configuration);

        // Act
        var run = await harness.Run("credentials", command);

        // Assert
        run.ExitCode.ShouldBe(exitCode);
        run.Output.ShouldBe(label + "  Example backup  The result.\n");
        var (declaration, isApply) = harness.CredentialRequests.ShouldHaveSingleItem();
        isApply.ShouldBe(command == "apply");
        declaration.Vault.ShouldNotBeNull().Distribution.ShouldBe("Example Linux");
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
        var run = await harness.Run("credentials", command);

        // Assert
        run.ShouldSucceed();
        var (declaration, _) = harness.CredentialRequests.ShouldHaveSingleItem();
        declaration.CredentialFile.ShouldBe(@"D:\Profiles\person\restic.env");
        declaration.Root.ShouldBe(@"D:\Profiles\person");
    }

    [Fact]
    public async Task A_configuration_without_the_section_is_refused()
    {
        // Arrange
        using BackupsHarness harness = new();

        // Act
        var run = await harness.Run("credentials", "apply");

        // Assert
        run.ShouldFail(2, "no windowsTask section");
        harness.CredentialRequests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public async Task A_state_that_cannot_be_established_is_a_refusal(Type type)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(type);
        using BackupsHarness harness = new() { TaskFailure = (Exception)Activator.CreateInstance(type, "the vault is locked")! };
        harness.WriteConfiguration(Configuration);

        // Act
        var run = await harness.Run("credentials", "plan");

        // Assert
        run.ShouldFail(2, "the vault is locked");
    }

    [LinuxFact]
    public async Task The_credentials_commands_are_refused_on_another_platform()
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteConfiguration(Configuration);
        var configuration = await BackupsConfiguration.Read(harness.Root, TestContext.Current.CancellationToken);
        Func<Task> run = async () => await BackupsHost.Current().RunCredentials(configuration.WindowsTask!, false, TestContext.Current.CancellationToken);

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("This command needs Windows.");
    }
}
