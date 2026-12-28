using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Guards that the tests do not depend on the file mode mask of the shell that starts them.</summary>
public sealed class TestFileModeMaskTests
{
    private const UnixFileMode ForOthers = UnixFileMode.GroupWrite | UnixFileMode.OtherWrite;

    /// <summary>Gets a value indicating whether the system has file modes.</summary>
    public static bool IsUnix => !OperatingSystem.IsWindows();

    [Fact(SkipUnless = nameof(IsUnix), Skip = "Windows has no file mode mask.")]
    [UnsupportedOSPlatform("windows")]
    public void A_directory_that_a_test_creates_cannot_be_changed_by_the_group_or_by_others()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var created = Path.Join(directory.Path, "created");
        var file = Path.Join(created, "file");

        // Act
        Directory.CreateDirectory(created);
        File.WriteAllText(file, "text");
        var directoryForOthers = File.GetUnixFileMode(created) & ForOthers;
        var fileForOthers = File.GetUnixFileMode(file) & ForOthers;

        // Assert
        directoryForOthers.ShouldBe(UnixFileMode.None);
        fileForOthers.ShouldBe(UnixFileMode.None);
    }
}
