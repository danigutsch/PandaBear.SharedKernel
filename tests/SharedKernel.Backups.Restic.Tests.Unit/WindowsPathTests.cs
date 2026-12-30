namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests which paths are accepted and the order in which their directories are checked.</summary>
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

    [Fact]
    public void A_profile_folder_can_end_with_a_separator()
    {
        // Act
        var path = WindowsPath.ResolveHome("~/notes", @"D:\");

        // Assert
        path.ShouldBe(@"D:\notes");
    }

    [Theory]
    [InlineData("CON", false)]
    [InlineData("nul", false)]
    [InlineData("Prn.txt", false)]
    [InlineData("AUX .log", false)]
    [InlineData("CONIN$", false)]
    [InlineData("conout$", false)]
    [InlineData("COM1", false)]
    [InlineData("com9.tar.gz", false)]
    [InlineData("LPT1.exe", false)]
    [InlineData("lpt\u00b2", false)]
    [InlineData("COM0", true)]
    [InlineData("COM10", true)]
    [InlineData("COMA", true)]
    [InlineData("Console", true)]
    [InlineData("backup.con", true)]
    public void A_name_of_a_device_is_no_file(string name, bool expected)
    {
        // Act
        bool[] accepted = [WindowsPath.IsName(name), WindowsPath.IsAbsolute($@"C:\{name}\restic.exe"), WindowsPath.IsAbsolute(@"C:\Tools\" + name)];

        // Assert
        accepted.ShouldBe([expected, expected, expected]);
    }
}
