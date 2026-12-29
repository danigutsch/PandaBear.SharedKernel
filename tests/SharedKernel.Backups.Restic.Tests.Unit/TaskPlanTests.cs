using System.Text;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests when the scheduled task is planned, registered, and refused.</summary>
[Trait(TestTraitNames.CapabilityName, "WindowsBackupTask")]
public sealed class TaskPlanTests : IDisposable
{
    private readonly WindowsTaskScenario _scenario = new();

    [Fact]
    public async Task A_plan_lists_every_difference_and_changes_nothing()
    {
        // Act
        var findings = await _scenario.Run(apply: false, isElevated: false);

        // Assert
        findings.Select(static finding => finding.Verdict).Distinct().ShouldBe([BackupVerdict.Pending]);
        findings.Count.ShouldBe(4);
        findings[^1].Message.ShouldBe("Register the task.");
        _scenario.Files.Published.ShouldBeEmpty();
        _scenario.Store.Registrations.ShouldBeEmpty();
    }

    [Fact]
    public async Task Apply_installs_the_files_registers_once_and_then_has_nothing_to_do()
    {
        // Act
        var first = await _scenario.Apply();
        var second = await _scenario.Apply(isElevated: false);
        var plan = await _scenario.Run(apply: false, isElevated: false);

        // Assert
        first.ShouldBe(BackupVerdict.Passed);
        second.ShouldBe(BackupVerdict.Passed);
        plan.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Passed);
        _scenario.Store.Registrations.ShouldBe([false]);
        _scenario.Store.Task!.Xml.ShouldContain("2026-11-20T12:00:00", StringComparison.Ordinal);
        _scenario.Files.Published.Count.ShouldBe(3);
    }

    [Fact]
    public async Task The_first_run_is_tomorrow_after_the_start_time()
    {
        // Act
        await _scenario.Run(apply: true, time: WindowsTaskScenario.Morning.AddHours(8));

        // Assert
        _scenario.Store.Task!.Xml.ShouldContain("2026-11-21T12:00:00", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Apply_without_elevation_is_refused_before_any_change()
    {
        // Act
        var verdict = await _scenario.Apply(isElevated: false);

        // Assert
        verdict.ShouldBe(BackupVerdict.Refused);
        _scenario.Files.Published.ShouldBeEmpty();
        _scenario.Store.Registrations.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_changed_declaration_updates_the_task()
    {
        // Arrange
        await _scenario.Apply();
        _scenario.Declare(static declaration => declaration with { Excludes = [] });

        // Act
        var plan = await _scenario.Run(apply: false);
        var verdict = await _scenario.Apply();

        // Assert
        plan.Count.ShouldBe(2);
        plan[^1].Message.ShouldBe("Update the task.");
        verdict.ShouldBe(BackupVerdict.Passed);
        _scenario.Store.Registrations.ShouldBe([false, true]);
    }

    [Fact]
    public async Task A_missing_file_of_a_current_task_is_installed_without_a_registration()
    {
        // Arrange
        await _scenario.Apply();
        _scenario.Files.Installed.Clear();

        // Act
        var verdict = await _scenario.Apply();

        // Assert
        verdict.ShouldBe(BackupVerdict.Passed);
        _scenario.Store.Registrations.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task An_unknown_task_is_refused_and_kept()
    {
        // Arrange
        await _scenario.Apply();
        _scenario.Edit("<Source>Example.Backup", "<Source>Other");
        var task = _scenario.Store.Task;
        _scenario.Files.Installed.Clear();
        _scenario.Files.Published.Clear();

        // Act
        var verdict = await _scenario.Apply();

        // Assert
        verdict.ShouldBe(BackupVerdict.Refused);
        _scenario.Store.Task.ShouldBe(task);
        _scenario.Files.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_task_that_changes_during_the_installation_is_not_replaced()
    {
        // Arrange
        RegisteredTask other = new("<other />", false, false);
        _scenario.Files.OnPublish = () => _scenario.Store.Task = other;

        // Act
        var verdict = await _scenario.Apply();

        // Assert
        verdict.ShouldBe(BackupVerdict.Refused);
        _scenario.Store.Task.ShouldBe(other);
        _scenario.Store.Registrations.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_task_that_appears_during_the_checks_stops_the_installation()
    {
        // Arrange
        _scenario.Files.OnCheck = () => _scenario.Store.Task = new RegisteredTask("<other />", false, false);

        // Act
        var verdict = await _scenario.Apply();

        // Assert
        verdict.ShouldBe(BackupVerdict.Refused);
        _scenario.Files.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_file_that_is_not_the_approved_one_after_its_installation_stops_the_registration()
    {
        // Arrange
        _scenario.Files.LosesFiles = true;

        // Act
        var verdict = await _scenario.Apply();

        // Assert
        verdict.ShouldBe(BackupVerdict.Refused);
        _scenario.Store.Registrations.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_registration_without_effect_is_not_a_success()
    {
        // Arrange
        _scenario.Store.Ignores = true;

        // Act
        var verdict = await _scenario.Apply();

        // Assert
        verdict.ShouldBe(BackupVerdict.Refused);
    }

    [Fact]
    public async Task A_failed_registration_can_be_tried_again()
    {
        // Arrange
        _scenario.Store.Rejects = true;
        Func<Task> apply = async () => await _scenario.Apply();
        await apply.ShouldThrow<InvalidOperationException>();
        _scenario.Store.Rejects = false;
        var published = _scenario.Files.Published.Count;

        // Act
        var verdict = await _scenario.Apply();

        // Assert
        verdict.ShouldBe(BackupVerdict.Passed);
        _scenario.Files.Published.Count.ShouldBe(published);
    }

    [Fact]
    public async Task A_directory_that_another_account_can_change_is_refused()
    {
        // Arrange
        _scenario.Files.IsOpenToOthers = true;
        Func<Task> apply = async () => await _scenario.Apply();

        // Act
        await apply.ShouldThrow<InvalidOperationException>();

        // Assert
        _scenario.Store.Registrations.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_declared_digest_the_bundled_worker_is_installed()
    {
        // Arrange
        var expected = _scenario.Declaration.WorkerSha256;
        var undeclared = _scenario.Declaration with { WorkerSha256 = null };

        // Act
        var (declaration, worker) = await WindowsBackupTask.ChooseWorker(undeclared, new WindowsTaskFiles(null, _scenario.WorkerPath, null), TestContext.Current.CancellationToken);

        // Assert
        declaration.WorkerSha256.ShouldBe(expected);
        worker.ShouldBe(_scenario.WorkerPath);
    }

    [Fact]
    public async Task A_plan_without_the_digest_of_a_worker_is_refused()
    {
        // Arrange
        _scenario.Declare(static declaration => declaration with { WorkerSha256 = null });
        Func<Task> plan = async () => await _scenario.Run(apply: false);

        // Act
        var exception = await plan.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("has no digest", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_declared_digest_never_takes_the_bundled_worker()
    {
        // Act
        var (declaration, worker) = await WindowsBackupTask.ChooseWorker(_scenario.Declaration, new WindowsTaskFiles(null, "bundled.exe", null), TestContext.Current.CancellationToken);

        // Assert
        declaration.ShouldBe(_scenario.Declaration);
        worker.ShouldBeNull();
    }

    [Theory]
    [InlineData(true, "--worker needs the digest")]
    [InlineData(false, "without the backup worker")]
    public async Task Without_a_declared_digest_only_a_bundled_worker_is_accepted(bool isNamed, string message)
    {
        // Arrange
        var undeclared = _scenario.Declaration with { WorkerSha256 = null };
        Func<Task> choose = async () => await WindowsBackupTask.ChooseWorker(
            undeclared, isNamed ? new WindowsTaskFiles(_scenario.WorkerPath, _scenario.WorkerPath, null) : new WindowsTaskFiles(null, null, null), TestContext.Current.CancellationToken);

        // Act
        var exception = await choose.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_worker_with_another_digest_is_refused()
    {
        // Arrange
        _scenario.Declare(static declaration => declaration with { WorkerSha256 = new string('0', 64) });
        Func<Task> apply = async () => await _scenario.Apply();

        // Act
        var exception = await apply.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("does not have the declared SHA-256", StringComparison.Ordinal);
        _scenario.Files.Published.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_worker_that_is_needed_and_not_given_names_the_option()
    {
        // Arrange
        _scenario.WorkerPath = null;
        Func<Task> plan = async () => await _scenario.Run(apply: false);

        // Act
        var exception = await plan.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("--worker", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_approved_file_that_is_not_the_worker_is_refused()
    {
        // Arrange
        _scenario.UseWorker(Encoding.UTF8.GetBytes("not a program"));
        Func<Task> apply = async () => await _scenario.Apply();

        // Act
        var exception = await apply.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("not the backup worker", StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
