using System.ComponentModel;
using System.Text;
using System.Text.Json;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests one run of the scheduled backup.</summary>
[Trait(TestTraitNames.CapabilityName, "WindowsBackupWorker")]
public sealed class WindowsJobTests
{
    [Fact]
    public void The_settings_of_a_job_never_hold_a_path_below_an_unresolved_profile_folder()
    {
        // Arrange
        var declaration = WindowsTaskScenario.Declare();
        ApprovedFile restic = new(@"C:\Tools\Backup\restic.exe", new string('A', 64));
        Func<object> root = () => WindowsJobSettings.Create(declaration with { Root = "~" }, restic);
        Func<object> credentialFile = () => WindowsJobSettings.Create(declaration with { CredentialFile = "~/restic.env" }, restic);

        // Act
        Exception[] refusals = [root.ShouldThrow<InvalidOperationException>(), credentialFile.ShouldThrow<InvalidOperationException>()];

        // Assert
        refusals.ShouldAllSatisfy(static refusal => refusal.Message.ShouldContain("must be absolute paths", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_backup_probes_the_repository_and_reads_the_directory_through_a_snapshot()
    {
        // Arrange
        WindowsJobScenario job = new(0, 0);

        // Act
        var run = await job.Run();

        // Assert
        run.ShouldSucceed();
        job.Runner.Runs.Select(static call => call.FileName).Distinct().ShouldBe([job.Restic.Path]);
        job.Runner.Runs[0].Arguments.ShouldBe(["--cache-dir", @"C:\Tools\Backup\cache", "--no-lock", "cat", "config"]);
        job.Runner.Runs[1].Arguments.ShouldBe([
            "--cache-dir", @"C:\Tools\Backup\cache", "backup", "--json", "--quiet", "--use-fs-snapshot", "--exclude-caches", "--iexclude", "*.vhdx", "--iexclude", ".ssh", "--iexclude", "C:/Users/example/restic.env", "--", @"C:\Users\example"]);
    }

    [Fact]
    public void A_task_with_a_vault_also_leaves_out_the_files_that_exist_while_the_credentials_are_written()
    {
        // Arrange
        var declaration = WindowsTaskScenario.Declare();
        ApprovedFile restic = new(@"C:\Tools\Backup\restic.exe", declaration.ResticSha256);

        // Act
        var job = WindowsJobSettings.Create(declaration with { Vault = WindowsCredentialScenario.Declare() }, restic);

        // Assert
        job.Excludes.ShouldBe(["*.vhdx", ".ssh", "C:/Users/example/.restic.env.backups-pending", "C:/Users/example/.restic.env.backups-lock"]);
        WindowsJobSettings.Create(declaration, restic).Excludes.ShouldBe(["*.vhdx", ".ssh"]);
    }

    [Fact]
    public async Task Passwords_reach_restic_only_through_a_cleared_environment()
    {
        // Arrange
        WindowsJobScenario job = new(0, 0);
        string[] allowed =
        [
            "PATH", "SystemRoot", "SystemDrive", "TEMP", "TMP", "ProgramData",
            "RESTIC_REPOSITORY", "RESTIC_PASSWORD", "RESTIC_REST_USERNAME", "RESTIC_REST_PASSWORD",
        ];

        // Act
        var run = await job.Run();

        // Assert
        var backup = job.Runner.Runs[1];
        backup.StartInfo.Environment["RESTIC_PASSWORD"].ShouldBe(WindowsJobScenario.Password);
        backup.StartInfo.Environment.Keys.Except(allowed, StringComparer.Ordinal).ShouldBeEmpty();
        string.Join(' ', backup.Arguments).ShouldNotContain("password-value", StringComparison.Ordinal);
        run.Output.ShouldNotContain("password-value", StringComparison.Ordinal);
        run.Error.ShouldBeEmpty();
    }

    [Fact]
    public async Task Restic_gets_no_directory_that_the_account_can_choose()
    {
        // Arrange
        WindowsJobScenario job = new(0, 0);

        // Act
        var run = await job.Run();

        // Assert
        run.ShouldSucceed();
        var environment = job.Runner.Runs[1].StartInfo.Environment;
        string?[] values = [environment["TEMP"], environment["TMP"], environment["PATH"], environment["SystemRoot"], environment["SystemDrive"], environment["ProgramData"]];
        values.ShouldBe([@"C:\Tools\Backup\temp", @"C:\Tools\Backup\temp", @"C:\Windows\System32", @"C:\Windows", "C:", @"C:\ProgramData"]);
        job.Files.Prepared.ShouldBe([@"C:\Tools\Backup\temp", @"C:\Tools\Backup\cache"]);
    }

    [Theory]
    [InlineData(WindowsJobScenario.WorkerPath)]
    [InlineData(@"C:\Tools\Backup\temp")]
    [InlineData(@"C:\Tools\Backup\cache")]
    public async Task A_worker_or_directory_of_restic_that_another_account_can_replace_starts_nothing(string path)
    {
        // Arrange
        WindowsJobScenario job = new(0, 0);
        job.Files.ReplaceablePath = path;

        // Act
        var run = await job.Run();

        // Assert
        run.ShouldFail(2, "can replace the file");
        job.Runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_repository_is_created()
    {
        // Arrange
        WindowsJobScenario job = new(10, 0, 0);

        // Act
        var run = await job.Run();

        // Assert
        run.ShouldSucceed();
        job.Runner.Runs[1].Arguments.ShouldBe(["--cache-dir", @"C:\Tools\Backup\cache", "init"]);
    }

    [Fact]
    public async Task A_repository_that_another_run_created_is_used()
    {
        // Arrange
        WindowsJobScenario job = new(10, 1, 0, 0);

        // Act
        var run = await job.Run();

        // Assert
        run.ShouldSucceed();
        job.Runner.Runs.Count.ShouldBe(4);
    }

    [Theory]
    [InlineData(1, 12)]
    [InlineData(3, 10, 1, 10)]
    public async Task A_repository_that_does_not_open_gets_no_backup(int runs, params int[] exitCodes)
    {
        // Arrange
        WindowsJobScenario job = new(exitCodes);

        // Act
        var run = await job.Run();

        // Assert
        run.ExitCode.ShouldBe(1);
        job.Runner.Runs.Count.ShouldBe(runs);
        job.Runner.Runs.ShouldNotContain(static call => call.Arguments.Contains("backup"));
    }

    [Theory]
    [InlineData(3, 3)]
    [InlineData(1, 1)]
    public async Task A_backup_that_restic_does_not_complete_is_not_a_success(int restic, int expected)
    {
        // Arrange
        WindowsJobScenario job = new(0, restic);

        // Act
        var run = await job.Run();

        // Assert
        run.ExitCode.ShouldBe(expected);
    }

    [Fact]
    public async Task A_diagnostic_of_a_successful_backup_needs_attention()
    {
        // Arrange
        WindowsJobScenario job = new() { Runner = ScriptedProcessRunner.InOrder(new ProcessOutput(0, string.Empty), new ProcessOutput(0, string.Empty, "error: failed to create snapshot")) };

        // Act
        var run = await job.Run();

        // Assert
        run.ExitCode.ShouldBe(3);
        run.Output.ShouldNotContain("failed to create", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/laptop/files", "/laptop/other")]
    [InlineData("https://", "http://")]
    [InlineData("USERNAME=laptop", "USERNAME=desktop")]
    [InlineData("RESTIC_REST_PASSWORD=account-password-value\r\n", "")]
    [InlineData("RESTIC_PASSWORD=", "RESTIC_PASSWORD_COMMAND=")]
    public async Task Credentials_for_something_else_are_refused(string before, string after)
    {
        // Arrange
        WindowsJobScenario job = new();
        job.EditCredentials(before, after);

        // Act
        var run = await job.Run();

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldNotContain("password-value", StringComparison.Ordinal);
        job.Runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_directory_on_a_network_drive_is_refused()
    {
        // Arrange
        WindowsJobScenario job = new();
        job.Files.IsNetworkDrive = true;

        // Act
        var run = await job.Run();

        // Assert
        run.ShouldFail(2, "fixed local drive");
        job.Runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_worker_without_administrator_rights_is_refused()
    {
        // Arrange
        WindowsJobScenario job = new() { IsElevated = false };

        // Act
        var run = await job.Run();

        // Assert
        run.ShouldFail(2, "administrator rights");
    }

    [Fact]
    public async Task A_replaced_restic_does_not_run()
    {
        // Arrange
        WindowsJobScenario job = new();
        job.Files.Installed[job.Restic.Path] = Encoding.UTF8.GetBytes("another program");

        // Act
        var run = await job.Run();

        // Assert
        run.ShouldFail(2, "not the approved file");
        job.Runner.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("secret-text")]
    [InlineData("null")]
    [InlineData("""{"version":2,"restic":"a","resticSha256":"b","repository":"c","account":"d","credentialFile":"e","root":"f","excludes":[]}""")]
    public async Task Settings_that_are_not_understood_are_refused(string settings)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(settings);
        WindowsJobScenario job = new();
        job.Install(Encoding.UTF8.GetBytes(settings));

        // Act
        var run = await job.Run();

        // Assert
        run.ShouldFail(2, "settings of the job");
        run.Error.ShouldNotContain("secret-text", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Settings_larger_than_the_limit_are_refused()
    {
        // Arrange
        WindowsJobScenario job = new();
        job.Install(new byte[(1024 * 1024) + 1]);

        // Act
        var run = await job.Run();

        // Assert
        run.ShouldFail(2, "settings of the job");
    }

    [Theory]
    [InlineData(typeof(TimeoutException))]
    [InlineData(typeof(Win32Exception))]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(IOException))]
    public async Task A_restic_that_does_not_run_is_a_failed_backup_without_details(Type type)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(type);
        WindowsJobScenario job = new() { Runner = ScriptedProcessRunner.Throwing((Exception)Activator.CreateInstance(type)!) };

        // Act
        var run = await job.Run();

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldBe("restic did not start or did not end as expected.\n");
        run.Error.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(typeof(NotSupportedException))]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(Win32Exception))]
    public async Task Access_rules_that_cannot_be_read_are_a_refusal(Type type)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(type);
        WindowsJobScenario job = new();
        job.Files.OnCheck = () => throw (Exception)Activator.CreateInstance(type)!;

        // Act
        var run = await job.Run();

        // Assert
        run.ShouldFail(2, "The owner or the access rules of a file cannot be read.");
        job.Runner.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData]
    [InlineData("run")]
    [InlineData("run", "--settings", "job.json", "--sha256", "00")]
    public async Task Other_arguments_are_refused(params string[] arguments)
    {
        // Arrange
        WindowsJobScenario job = new();

        // Act
        var run = await job.Run(arguments);

        // Assert
        run.ShouldFail(2, "Usage:");
    }

    [Fact]
    public async Task The_worker_prints_the_identity_that_the_installation_looks_for()
    {
        // Arrange
        WindowsJobScenario job = new();

        // Act
        var run = await job.Run("--identity");

        // Assert
        run.ShouldSucceed();
        run.Output.Trim().ShouldBe(Encoding.ASCII.GetString(WorkerImage.Identity));
    }

    [LinuxFact]
    public async Task The_worker_is_refused_on_another_platform()
    {
        // Arrange
        using InvariantStringWriter output = new();
        using InvariantStringWriter error = new();

        // Act
        var exitCode = await WindowsBackupWorker.Run(
            ["run", "--settings", @"C:\Tools\Backup\job.json", "--sha256", new string('0', 64)], output, error, TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(2);
        error.ToString().ShouldContain("needs Windows", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_declaration_that_excludes_cloud_files_tells_restic()
    {
        // Arrange
        WindowsJobScenario job = new(0, 0);
        job.Install(JsonSerializer.SerializeToUtf8Bytes(
            WindowsJobSettings.Create(WindowsTaskScenario.Declare() with { ExcludeCloudFiles = true }, job.Restic), BackupsJsonContext.Default.WindowsJobDocument));

        // Act
        var run = await job.Run();

        // Assert
        run.ShouldSucceed();
        job.Runner.Runs[1].Arguments.ShouldContain("--exclude-cloud-files");
    }

    [Fact]
    public async Task A_declaration_sets_how_many_logs_are_kept()
    {
        // Arrange
        WindowsJobScenario job = new(0, 0);
        job.Install(JsonSerializer.SerializeToUtf8Bytes(
            WindowsJobSettings.Create(WindowsTaskScenario.Declare() with { KeptLogs = 3 }, job.Restic), BackupsJsonContext.Default.WindowsJobDocument));

        // Act
        var run = await job.Run();

        // Assert
        run.ShouldSucceed();
        job.Files.Pruned.ShouldBe([(@"C:\Tools\Backup\reports", "backup-*.log", 3)]);
    }

    [Theory]
    [InlineData(0, "complete", 0)]
    [InlineData(3, "incomplete", 3)]
    [InlineData(1, "failed", 1)]
    public async Task Every_backup_leaves_a_report(int restic, string result, int exitCode)
    {
        // Arrange
        WindowsJobScenario job = new(0, restic);

        // Act
        await job.Run();

        // Assert
        using var report = JsonDocument.Parse(job.Files.Report(WindowsJobScenario.ReportPath));
        report.RootElement.GetProperty("result").GetString().ShouldBe(result);
        report.RootElement.GetProperty("exitCode").GetInt32().ShouldBe(exitCode);
        job.Files.Pruned.ShouldBe([(@"C:\Tools\Backup\reports", "backup-*.log", 14)]);
    }

    [Fact]
    public async Task A_report_counts_the_errors_by_kind_and_names_their_paths()
    {
        // Arrange
        const string Errors = """
            {"message_type":"error","error":{"message":"read C:\\a: Access is denied."},"during":"archival","item":"C:\\a"}
            {"message_type":"error","error":{"message":"read C:\\b: Access is denied."},"during":"archival","item":"C:\\b"}
            {"message_type":"error","error":{"message":"read C:\\b: Access is denied."},"during":"scan","item":"C:\\b"}
            {"message_type":"exit_error","code":3,"message":"Warning: at least one source file could not be read"}
            """;
        WindowsJobScenario job = new()
        {
            Runner = ScriptedProcessRunner.InOrder(
                new ProcessOutput(0, string.Empty), new ProcessOutput(3, """{"message_type":"summary","snapshot_id":"0123abcd"}""", Errors)),
        };

        // Act
        await job.Run();

        // Assert
        using var report = JsonDocument.Parse(job.Files.Report(WindowsJobScenario.ReportPath));
        var root = report.RootElement;
        root.GetProperty("snapshot").GetString().ShouldBe("0123abcd");
        root.GetProperty("errors").GetInt32().ShouldBe(2);
        root.GetProperty("kinds")[0].GetProperty("message").GetString().ShouldBe("read <path>: Access is denied.");
        root.GetProperty("kinds")[0].GetProperty("count").GetInt32().ShouldBe(2);
        root.GetProperty("paths").EnumerateArray().Select(static path => path.GetString()).ShouldBe([@"C:\a", @"C:\b"]);
    }

    [Fact]
    public async Task A_refusal_replaces_the_report_of_an_earlier_run()
    {
        // Arrange
        WindowsJobScenario job = new();
        job.EditCredentials("laptop", "desktop");

        // Act
        var run = await job.Run();

        // Assert
        run.ExitCode.ShouldBe(2);
        using var report = JsonDocument.Parse(job.Files.Report(WindowsJobScenario.ReportPath));
        report.RootElement.GetProperty("result").GetString().ShouldBe("refused");
    }

    [Fact]
    public async Task A_report_that_cannot_be_written_does_not_change_the_result_of_the_backup()
    {
        // Arrange
        WindowsJobScenario job = new(0, 0);
        job.Files.ReplaceablePath = WindowsJobScenario.ReportPath;

        // Act
        var run = await job.Run();

        // Assert
        run.ShouldSucceed();
        job.Files.Reports.Keys.ShouldNotContain(WindowsJobScenario.ReportPath);
    }

    [Fact]
    public async Task A_directory_of_logs_that_another_account_can_change_fails_the_backup_and_closes_the_log()
    {
        // Arrange
        WindowsJobScenario job = new(0, 0);
        job.Files.ReplaceablePath = @"C:\Tools\Backup\reports";

        // Act
        var run = await job.Run();

        // Assert
        run.ExitCode.ShouldBe(1);
        job.Runner.Runs.ShouldNotContain(static call => call.Arguments.Contains("backup"));
        var log = job.Files.Reports.ShouldHaveSingleItem(static report => report.Key.EndsWith(".log", StringComparison.Ordinal));
        log.Value.CanWrite.ShouldBeFalse();
    }
}
