namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests what a restore with the real restic brings back from a backup of the Windows job.</summary>
[Trait(TestTraitNames.CapabilityName, "WindowsBackupWorker")]
public sealed class ResticRestoreTests
{
    [Fact(SkipType = typeof(ResticProgram), SkipUnless = nameof(ResticProgram.IsAvailable), Skip = ResticProgram.UnavailableReason)]
    public async Task A_restore_brings_back_every_file_that_no_exclude_matches()
    {
        // Arrange
        using ResticRestoreScenario backup = new("*.vhdx", ".ssh", "Local/Scratch", "tools/**/keys.txt", "Ärger", "note?.tmp");
        string[] kept = ["Documents/.ssh-notes.txt", "Documents/letter.txt", "Local/Scratches/draft.txt", "Local/note10.tmp", "Scratch/plan.txt", "tools/keys.txt.md"];
        backup.Write(kept);
        backup.Write("Documents/.SSH/id", "Local/Scratch/deep/file.txt", "Local/note1.tmp", "disks/Data.VHDX", "tools/a/b/Keys.txt", "tools/keys.txt", "äRGER/list.txt");

        // Act
        var run = await backup.BackUp();
        var restored = await backup.Restore();

        // Assert
        run.ShouldSucceed();
        restored.ShouldBe(kept);
        backup.Expected().ShouldBe(restored);
    }

    [Fact(SkipType = typeof(ResticProgram), SkipUnless = nameof(ResticProgram.IsAvailable), Skip = ResticProgram.UnavailableReason)]
    public async Task A_restore_brings_back_only_the_tag_of_a_cache()
    {
        // Arrange
        using ResticRestoreScenario backup = new();
        backup.Write("Documents/letter.txt", "cache/generated.bin");
        backup.MarkCache("cache");

        // Act
        var run = await backup.BackUp();
        var restored = await backup.Restore();

        // Assert
        run.ShouldSucceed();
        restored.ShouldBe(["Documents/letter.txt", "cache/CACHEDIR.TAG"]);
    }

    [Fact(SkipType = typeof(ResticProgram), SkipUnless = nameof(ResticProgram.IsAvailable), Skip = ResticProgram.UnavailableReason)]
    public async Task A_second_backup_reads_unchanged_directories_from_the_cache()
    {
        // Arrange
        using ResticRestoreScenario backup = new();
        backup.Write("Documents/letter.txt", "Documents/deep/note.txt");
        var first = await backup.BackUp();
        first.ShouldSucceed();
        backup.HideRepositoryData();

        // Act
        var second = await backup.BackUp();

        // Assert
        second.ShouldSucceed();
    }

    [Fact(SkipType = typeof(ResticProgram), SkipUnless = nameof(ResticProgram.IsAvailable), Skip = ResticProgram.UnavailableReason)]
    public async Task A_damaged_cache_does_not_change_the_backup()
    {
        // Arrange
        using ResticRestoreScenario backup = new();
        backup.Write("Documents/letter.txt");
        var first = await backup.BackUp();
        first.ShouldSucceed();
        backup.DamageCache();
        backup.Write("Documents/new.txt");

        // Act
        var second = await backup.BackUp();
        var restored = await backup.Restore();

        // Assert
        second.ShouldSucceed();
        restored.ShouldBe(["Documents/letter.txt", "Documents/new.txt"]);
    }
}
