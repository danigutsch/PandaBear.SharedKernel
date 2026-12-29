namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests when the credential file of the scheduled backup is written, and what is refused.</summary>
[Trait(TestTraitNames.CapabilityName, "WindowsBackupTask")]
public sealed class WindowsCredentialPlanTests
{
    private readonly WindowsCredentialScenario _scenario = new();

    [Fact]
    public async Task A_plan_reports_a_missing_file_and_writes_nothing()
    {
        // Act
        var finding = await _scenario.Run(apply: false);

        // Assert
        finding.ShouldBe(new BackupFinding("Example backup", BackupVerdict.Pending, $"Write {WindowsCredentialScenario.CredentialFile}: it does not exist."));
        _scenario.Files.Changes.ShouldBeEmpty();
        _scenario.System.Files.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_file_is_written_beside_its_place_and_then_moved()
    {
        // Act
        var finding = await _scenario.Run(apply: true);

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Passed);
        finding.Message.ShouldHoldNoSecret();
        _scenario.Read(WindowsCredentialScenario.CredentialFile).ShouldBe(WindowsCredentialScenario.Content);
        _scenario.Files.Changes.ShouldBe(
        [
            "lock " + WindowsCredentialScenario.Lock,
            "create " + WindowsCredentialScenario.Pending,
            "replace " + WindowsCredentialScenario.CredentialFile,
        ]);
        _scenario.Files.IsLocked.ShouldBeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_file_with_the_same_credentials_in_another_form_is_kept(bool apply)
    {
        // Arrange
        var lines = WindowsCredentialScenario.Content.TrimEnd('\n').Split('\n').Reverse();
        _scenario.Write(WindowsCredentialScenario.CredentialFile, "# written by hand\r\n" + string.Join("\r\n", lines));

        // Act
        var finding = await _scenario.Run(apply);

        // Assert
        finding.ShouldBe(new BackupFinding("Example backup", BackupVerdict.Passed, $"{WindowsCredentialScenario.CredentialFile} holds the credentials of the vault."));
        _scenario.Files.Changes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(WindowsCredentialScenario.RepositoryPassword, "another-value")]
    [InlineData(WindowsCredentialScenario.AccountPassword, "another-value")]
    [InlineData("=laptop\n", "=desktop\n")]
    [InlineData("laptop/files", "laptop/other")]
    [InlineData("RESTIC_PASSWORD", "UNKNOWN")]
    public async Task A_file_that_the_job_refuses_or_that_has_another_password_is_replaced(string before, string after)
    {
        // Arrange
        _scenario.Write(WindowsCredentialScenario.CredentialFile, WindowsCredentialScenario.Content.Replace(before, after, StringComparison.Ordinal));

        // Act
        var planned = await _scenario.Run(apply: false);

        // Assert
        planned.Verdict.ShouldBe(BackupVerdict.Pending);
        planned.Message.ShouldEndWith("it does not hold the credentials of the vault.", StringComparison.Ordinal);
        var applied = await _scenario.Run(apply: true);
        applied.Verdict.ShouldBe(BackupVerdict.Passed);
        _scenario.Read(WindowsCredentialScenario.CredentialFile).ShouldBe(WindowsCredentialScenario.Content);
    }

    [Fact]
    public async Task A_file_with_the_right_content_that_another_account_can_read_is_replaced()
    {
        // Arrange
        _scenario.Write(WindowsCredentialScenario.CredentialFile, WindowsCredentialScenario.Content, WindowsCredentialScenario.Shared);

        // Act
        var planned = await _scenario.Run(apply: false);

        // Assert
        planned.Verdict.ShouldBe(BackupVerdict.Pending);
        planned.Message.ShouldEndWith("another account owns it or has access to it.", StringComparison.Ordinal);
        await _scenario.Run(apply: true);
        _scenario.System.Files[WindowsCredentialScenario.CredentialFile].Access.ShouldBe(FakeWindowsFileSystem.Private);
    }

    [Theory]
    [InlineData(WindowsCredentialScenario.Content)]
    [InlineData("RESTIC_PASSWORD=old")]
    public async Task A_temporary_file_of_an_interrupted_run_is_removed(string current)
    {
        // Arrange
        _scenario.Write(WindowsCredentialScenario.CredentialFile, current);
        _scenario.Write(WindowsCredentialScenario.Pending, "interrupted");

        // Act
        var planned = await _scenario.Run(apply: false);

        // Assert
        planned.Verdict.ShouldBe(BackupVerdict.Pending);
        await _scenario.Run(apply: true);
        _scenario.System.Files.Keys.ShouldNotContain(WindowsCredentialScenario.Pending);
        _scenario.Read(WindowsCredentialScenario.CredentialFile).ShouldBe(WindowsCredentialScenario.Content);
    }

    [Theory]
    [InlineData(WindowsCredentialScenario.Pending)]
    [InlineData(WindowsCredentialScenario.Lock)]
    public async Task A_file_of_another_account_in_the_place_of_an_own_one_is_refused_and_kept(string path)
    {
        // Arrange
        _scenario.Write(path, "foreign", WindowsCredentialScenario.Shared);
        Func<Task> run = async () => await _scenario.Run(apply: true);

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        _scenario.ShouldHaveRefused(exception, path + " is in the way");
    }

    [Theory]
    [InlineData(WindowsCredentialScenario.CredentialFile)]
    [InlineData(WindowsCredentialScenario.Pending)]
    [InlineData(WindowsCredentialScenario.Lock)]
    public async Task A_link_in_the_place_of_a_file_is_refused_and_closed(string path)
    {
        // Arrange
        _scenario.Write(path, WindowsCredentialScenario.Content, FakeWindowsFileSystem.Private with { IsLink = true });
        Func<Task> run = async () => await _scenario.Run(apply: true);

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        _scenario.ShouldHaveRefused(exception, path + " is a link");
        _scenario.System.Opened.ShouldNotBeNull().CanRead.ShouldBeFalse();
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"C:\Users")]
    [InlineData(WindowsCredentialScenario.Directory)]
    public async Task A_link_at_any_level_of_the_path_is_refused(string directory)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(directory);
        _scenario.System.Directories[directory] = FakeWindowsFileSystem.Private with { IsLink = true };
        Func<Task> run = async () => await _scenario.Run(apply: false);

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        _scenario.ShouldHaveRefused(exception, directory + " is a link");
    }

    [Fact]
    public async Task A_directory_in_the_place_of_the_file_is_refused()
    {
        // Arrange
        _scenario.System.Directories[WindowsCredentialScenario.CredentialFile] = FakeWindowsFileSystem.Private;
        Func<Task> run = async () => await _scenario.Run(apply: true);

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        _scenario.ShouldHaveRefused(exception, "is a directory, not a file");
    }

    [Fact]
    public async Task A_file_on_a_removable_or_network_drive_is_refused()
    {
        // Arrange
        _scenario.Path = @"Z:\restic.env";
        Func<Task> run = async () => await _scenario.Run(apply: true);

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        _scenario.ShouldHaveRefused(exception, "must be on a fixed local drive");
    }

    [Fact]
    public async Task Only_the_directory_of_the_file_is_created()
    {
        // Arrange
        _scenario.Path = WindowsCredentialScenario.Directory + @"\restic\restic.env";

        // Act
        var planned = await _scenario.Run(apply: false);

        // Assert
        planned.Message.ShouldEndWith("its directory does not exist.", StringComparison.Ordinal);
        _scenario.Files.Changes.ShouldBeEmpty();
        var applied = await _scenario.Run(apply: true);
        applied.Verdict.ShouldBe(BackupVerdict.Passed);
        _scenario.Files.Changes[0].ShouldBe("create " + WindowsCredentialScenario.Directory + @"\restic");
        _scenario.Read(_scenario.Path).ShouldBe(WindowsCredentialScenario.Content);
    }

    [Fact]
    public async Task A_missing_directory_above_that_of_the_file_is_refused()
    {
        // Arrange
        _scenario.Path = WindowsCredentialScenario.Directory + @"\missing\restic\restic.env";
        Func<Task> run = async () => await _scenario.Run(apply: true);

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        _scenario.ShouldHaveRefused(exception, @"\missing does not exist. Create it first.");
    }

    [Fact]
    public async Task A_second_writer_is_refused()
    {
        // Arrange
        _scenario.Files.OnLock = static () => throw new IOException("in use");
        Func<Task> run = async () => await _scenario.Run(apply: true);

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        _scenario.ShouldHaveRefused(exception, "Another run can be writing the credentials");
    }

    [Fact]
    public async Task A_file_that_another_run_wrote_before_the_lock_is_kept()
    {
        // Arrange
        _scenario.Files.OnLock = () => _scenario.Write(WindowsCredentialScenario.CredentialFile, WindowsCredentialScenario.Content);

        // Act
        var finding = await _scenario.Run(apply: true);

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Passed);
        _scenario.Files.Changes.ShouldBe(["lock " + WindowsCredentialScenario.Lock]);
    }

    [Fact]
    public async Task A_failed_move_keeps_the_previous_file_and_removes_the_temporary_one()
    {
        // Arrange
        _scenario.Write(WindowsCredentialScenario.CredentialFile, "RESTIC_PASSWORD=old");
        _scenario.Files.OnReplace = static () => throw new UnauthorizedAccessException("in use");
        Func<Task> run = async () => await _scenario.Run(apply: true);

        // Act
        await run.ShouldThrow<UnauthorizedAccessException>();

        // Assert
        _scenario.Read(WindowsCredentialScenario.CredentialFile).ShouldBe("RESTIC_PASSWORD=old");
        _scenario.System.Files.Keys.ShouldNotContain(WindowsCredentialScenario.Pending);
        _scenario.Files.IsLocked.ShouldBeFalse();
    }

    [Fact]
    public async Task A_file_that_is_not_as_expected_after_the_write_is_reported()
    {
        // Arrange
        _scenario.Files.OnReplace = () => _scenario.Write(WindowsCredentialScenario.Pending, WindowsCredentialScenario.Content, WindowsCredentialScenario.Shared);
        Func<Task> run = async () => await _scenario.Run(apply: true);

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe($"{WindowsCredentialScenario.CredentialFile} was written, but another account owns it or has access to it.");
    }

    [Fact]
    public async Task A_declaration_without_a_vault_is_refused()
    {
        // Arrange
        _scenario.Vault = null;
        Func<Task> run = async () => await _scenario.Run(apply: true);

        // Act
        var exception = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        _scenario.ShouldHaveRefused(exception, "has no windowsTask.vault section");
        _scenario.Runner.Runs.ShouldBeEmpty();
    }
}
