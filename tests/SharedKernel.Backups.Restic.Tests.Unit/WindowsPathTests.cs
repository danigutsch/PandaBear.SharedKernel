namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests the order in which the directories of a path are checked.</summary>
[Trait(TestTraitNames.CapabilityName, "WindowsBackupTask")]
public sealed class WindowsPathTests
{
    [Fact]
    public void The_directories_above_a_path_start_at_the_root_of_the_drive()
    {
        // Act
        var parents = WindowsPath.Parents(@"C:\Program Files\Example\temp");

        // Assert
        parents.ShouldBe([@"C:\", @"C:\Program Files", @"C:\Program Files\Example"]);
    }
}
