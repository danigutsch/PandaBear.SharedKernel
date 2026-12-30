using System.Runtime.Versioning;
using SharedKernel.IO;
using static SharedKernel.Workstation.Tests.Unit.GitScenario;
using static SharedKernel.Workstation.Tests.Unit.GitWriteScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests that a Git configuration is written only under the lock of Git, and that no interruption or other program loses a version.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHome")]
[UnsupportedOSPlatform("windows")]
public sealed class GitWriteTests
{
    private const string Old = "[alias]\n\told = status\n";
    private const string New = "[alias]\n\tnew = status\n";

    [UnixTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_replaced_version_stays_in_an_owner_only_directory(bool usesJournal)
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(Old);

        // Act
        var failure = await Write(git, New, usesJournal);

        // Assert
        failure.ShouldBeNull();
        git.Installed().ShouldBe(New);
        git.Home.ModeOf(Config).ShouldBe(HomeFileModes.OwnerOnly);
        File.GetUnixFileMode(git.RecoveryPath).ShouldBe(HomeFileModes.OwnerOnlyDirectory);
        var previous = git.Retained.ShouldHaveSingleItem();
        previous.ShouldStartWith("previous.", StringComparison.Ordinal);
        Content(git, previous).ShouldBe(Old);
        File.GetUnixFileMode(Path.Join(git.RecoveryPath, previous)).ShouldBe(HomeFileModes.OwnerOnly);
        File.Exists(LockOf(git)).ShouldBeFalse();
    }

    [UnixTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Only_the_newest_replaced_versions_stay(bool usesJournal)
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(Old);
        Directory.CreateDirectory(git.RecoveryPath, HomeFileModes.OwnerOnlyDirectory);
        DateTimeOffset start = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
        string[] expired = [$"previous.{Guid.CreateVersion7(start):N}", $"proposal.{Guid.CreateVersion7(start.AddDays(1)):N}"];
        string[] kept = [$"previous.{Guid.CreateVersion7(start.AddDays(2)):N}", $"rollback.{Guid.CreateVersion7(start):N}", "previous.example", $"previous.{Guid.NewGuid():N}"];
        foreach (var name in expired.Concat(kept))
        {
            await File.WriteAllTextAsync(Path.Join(git.RecoveryPath, name), "retained", TestContext.Current.CancellationToken);
        }

        // Act
        var failure = await Write(git, New, usesJournal, keptVersions: 2);

        // Assert
        failure.ShouldBeNull();
        Content(git, git.Retained.Except(kept).ShouldHaveSingleItem()).ShouldBe(Old);
        git.Retained.Length.ShouldBe(kept.Length + 1);
    }

    [UnixTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_missing_configuration_is_created_and_the_lock_is_released(bool usesJournal)
    {
        // Arrange
        using GitScenario git = new();

        // Act
        var failure = await Write(git, New, usesJournal);

        // Assert
        failure.ShouldBeNull();
        git.Installed().ShouldBe(New);
        git.Home.ModeOf(Config).ShouldBe(HomeFileModes.OwnerOnly);
        git.Retained.ShouldBeEmpty();
        File.Exists(LockOf(git)).ShouldBeFalse();
    }

    [UnixFact]
    public async Task A_lock_of_git_blocks_the_step_and_stays()
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(Old).With(Config + ".lock", New);

        // Act
        var report = await StepRun.Apply(git.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe(
            ".config/git/config: Git is changing the configuration, or a stopped Git command left config.lock. Run the command again when Git has ended, or remove that file yourself.");
        git.Installed().ShouldBe(Old);
        git.Home.Installed(Config + ".lock").ShouldBe(New);
    }

    [UnixFact]
    public async Task A_lock_of_git_does_not_matter_when_nothing_changes()
    {
        // Arrange
        using GitScenario git = new();
        var step = await git.Apply();
        git.With(Config + ".lock", string.Empty);

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Satisfied);
    }

    [UnixTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_lock_that_git_takes_after_the_observation_stops_the_change(bool usesJournal)
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(Old);

        // Act
        var failure = await Write(git, New, usesJournal, interfere: () => git.With(Config + ".lock", "Git"));

        // Assert
        failure.ShouldNotBeNull().ShouldContain("a stopped Git command left config.lock", StringComparison.Ordinal);
        git.Installed().ShouldBe(Old);
        git.Home.Installed(Config + ".lock").ShouldBe("Git");
        git.Retained.ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_configuration_that_changed_after_the_observation_is_kept(bool usesJournal)
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(Old);

        // Act
        var failure = await Write(git, New, usesJournal, interfere: () => git.WithConfig("; mine\n"));

        // Assert
        failure.ShouldBe("error: .config/git/config changed after it was read, and was kept. Run the command again.");
        git.Installed().ShouldBe("; mine\n");
        File.Exists(LockOf(git)).ShouldBeFalse();
    }

    [UnixTheory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task A_run_that_stopped_with_the_lock_is_tidied_by_the_next_one(bool usesJournal, bool hasLock)
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(Old);
        Directory.CreateDirectory(git.RecoveryPath, HomeFileModes.OwnerOnlyDirectory);
        var claim = Path.Join(git.RecoveryPath, "claim.0123456789abcdef0123456789abcdef");
        await File.WriteAllTextAsync(claim, "0123456789abcdef0123456789abcdef", TestContext.Current.CancellationToken);
        if (hasLock)
        {
            File.CreateHardLink(LockOf(git), claim);
        }

        // Act
        var descriptions = await Plan(git, Old, usesJournal);
        var failure = await Write(git, Old, usesJournal);

        // Assert
        descriptions.ShouldBe("finish an interrupted change of .config/git/config");
        failure.ShouldBeNull();
        git.Installed().ShouldBe(Old);
        git.Retained.ShouldBeEmpty();
        File.Exists(LockOf(git)).ShouldBeFalse();
    }

    [LinuxTheory]
    [InlineData(false, "proposal", Old)]
    [InlineData(true, "previous", New)]
    public async Task An_interrupted_exchange_leaves_a_complete_file_and_the_next_run_finishes_it(bool isExchanged, string retained, string published)
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(Old);
        await Interrupt(git, New, isExchanged);
        var interrupted = git.Installed();

        // Act
        var description = await Plan(git, New, usesJournal: true);
        var failure = await Write(git, New, usesJournal: true);

        // Assert
        interrupted.ShouldBe(published);
        description.ShouldBe("finish an interrupted change of .config/git/config");
        failure.ShouldBeNull();
        git.Installed().ShouldBe(New);
        git.Retained.ShouldContain(name => name.StartsWith(retained + ".", StringComparison.Ordinal));
        git.Retained.ShouldContain(static name => name.StartsWith("previous.", StringComparison.Ordinal));
        git.Retained.ShouldNotContain(static name => name.StartsWith("pending.", StringComparison.Ordinal) || name.StartsWith("claim.", StringComparison.Ordinal));
    }

    [LinuxFact]
    public async Task A_change_of_a_program_that_ignores_the_lock_comes_back()
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(Old);

        // Act
        var failure = await Write(git, New, usesJournal: true, exchange: (staged, active) =>
        {
            File.WriteAllText(active, "; mine\n");
            return AtomicExchange.TryExchange(staged, active);
        });

        // Assert
        failure.ShouldBe("error: Another program changed .config/git/config at the same time, and its version was kept. Check it, and run the command again.");
        git.Installed().ShouldBe("; mine\n");
        git.Retained.ShouldHaveSingleItem().ShouldStartWith("rollback.", StringComparison.Ordinal);
        File.Exists(LockOf(git)).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task An_unclear_interruption_is_left_to_the_user()
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(Old);
        await Interrupt(git, New, isExchanged: true);
        git.WithConfig("; mine\n");
        await File.WriteAllTextAsync(Pending(git), "; other\n", TestContext.Current.CancellationToken);

        // Act
        var observation = await StepRun.Plan(git.Step());

        // Assert
        observation.Reason!.ShouldContain("Check it and the entries in .config/git/.example-recovery-config that start with pending.", StringComparison.Ordinal);
        git.Installed().ShouldBe("; mine\n");
    }

    [LinuxFact]
    public async Task A_file_system_without_an_exchange_keeps_the_configuration()
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(Old);

        // Act
        var failure = await Write(git, New, usesJournal: true, exchange: static (_, _) => false);

        // Assert
        failure.ShouldBe("error: The file system cannot exchange two names atomically, so .config/git/config was not changed.");
        git.Installed().ShouldBe(Old);
        File.Exists(LockOf(git)).ShouldBeFalse();
    }

    [UnixTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_configuration_that_others_can_write_is_limited_to_its_owner(bool usesJournal)
    {
        // Arrange
        using GitScenario git = new();
        git.Home.WithInstalled(Config, Old, HomeFileModes.OwnerOnly | UnixFileMode.GroupWrite);

        // Act
        var description = await Plan(git, Old, usesJournal);
        var failure = await Write(git, Old, usesJournal);

        // Assert
        description.ShouldBe("correct the permissions of .config/git/config");
        failure.ShouldBeNull();
        git.Home.ModeOf(Config).ShouldBe(HomeFileModes.OwnerOnly);
    }

    [UnixTheory]
    [InlineData(true, "file", "is not a directory", SkipUnless = nameof(PlatformProbes.IsLinux), SkipType = typeof(PlatformProbes), Skip = PlatformProbes.NotLinuxReason)]
    [InlineData(false, "file", "must be a directory that belongs to the account")]
    [InlineData(true, "wide", "must belong to the account and have the permissions 0700", SkipUnless = nameof(PlatformProbes.IsLinux), SkipType = typeof(PlatformProbes), Skip = PlatformProbes.NotLinuxReason)]
    [InlineData(false, "wide", "must be a directory that belongs to the account")]
    [InlineData(true, "link", "is not a directory", SkipUnless = nameof(PlatformProbes.IsLinux), SkipType = typeof(PlatformProbes), Skip = PlatformProbes.NotLinuxReason)]
    [InlineData(false, "link", "must be a directory that belongs to the account")]
    public async Task A_recovery_directory_that_is_not_private_blocks_the_write(bool usesJournal, string problem, string expected)
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(Old);
        switch (problem)
        {
            case "file":
                await File.WriteAllTextAsync(git.RecoveryPath, string.Empty, TestContext.Current.CancellationToken);
                break;
            case "wide":
                Directory.CreateDirectory(git.RecoveryPath);
                File.SetUnixFileMode(git.RecoveryPath, HomeFileModes.OwnerOnlyDirectory | UnixFileMode.OtherRead);
                break;
            default:
                Directory.CreateSymbolicLink(git.RecoveryPath, git.Home.Home);
                break;
        }

        // Act
        var reason = await Write(git, New, usesJournal);

        // Assert
        reason.ShouldNotBeNull().ShouldContain(expected, StringComparison.Ordinal);
        git.Installed().ShouldBe(Old);
    }
}
