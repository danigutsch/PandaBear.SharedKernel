using System.Runtime.Versioning;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Verifies who owns a Linux directory.</summary>
[SupportedOSPlatform("linux")]
public sealed class LinuxDirectoryTests : IDisposable
{
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private readonly TemporaryDirectory _directory = new();

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();

    [LinuxFact]
    public void A_directory_that_the_process_created_is_its_own_and_keeps_its_mode()
    {
        // Arrange
        var path = Directory.CreateDirectory(Path.Join(_directory.Path, "keys"), Private).FullName;

        // Act
        var isOwned = LinuxDirectory.IsOwnedByCurrentUser(path);

        // Assert
        isOwned.ShouldBeTrue();
        File.GetUnixFileMode(path).ShouldBe(Private);
    }

    [LinuxFact]
    public void A_directory_of_another_user_is_not_owned()
    {
        // Arrange
        var other = LinuxFileEntry.EffectiveUser() + 1;

        // Act
        var isOwned = LinuxDirectory.IsOwnedBy(_directory.Path, other);

        // Assert
        isOwned.ShouldBeFalse();
    }

    [AccessDenialFact]
    public void A_directory_that_the_owner_cannot_read_is_still_its_own()
    {
        // Arrange
        var path = Directory.CreateDirectory(Path.Join(_directory.Path, "keys"), UnixFileMode.UserWrite | UnixFileMode.UserExecute).FullName;
        var isOwned = false;

        // Act
        var error = Record.Exception(() => isOwned = LinuxDirectory.IsOwnedByCurrentUser(path));
        var mode = File.GetUnixFileMode(path);
        File.SetUnixFileMode(path, Private);

        // Assert
        error.ShouldBeNull();
        mode.ShouldBe(UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        isOwned.ShouldBeTrue();
    }

    [LinuxFact]
    public void Links_files_and_invalid_names_are_refused()
    {
        // Arrange
        var link = Path.Join(_directory.Path, "link");
        var file = Path.Join(_directory.Path, "file");
        Directory.CreateSymbolicLink(link, _directory.Path);
        File.WriteAllText(file, "content");

        // Act
        Exception?[] unreadable =
            [.. new[] { link, file, file + ".missing" }.Select(static path => Record.Exception(() => LinuxDirectory.IsOwnedByCurrentUser(path)))];
        Exception?[] invalid = [.. new[] { string.Empty, "name\0suffix" }.Select(static path => Record.Exception(() => LinuxDirectory.IsOwnedByCurrentUser(path)))];

        // Assert
        unreadable.ShouldAllSatisfy(static exception => exception.ShouldBeOfType<IOException>());
        invalid.ShouldAllSatisfy(static exception => exception.ShouldBeOfType<ArgumentException>());
    }
}
