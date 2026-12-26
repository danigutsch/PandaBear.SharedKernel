using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Checks that publication and its cleanup stay relative to the retained directory.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class ReviewedDirectoryTests
{
    [LinuxFact]
    [UnsupportedOSPlatform("windows")]
    public void An_unavailable_directory_identity_or_deleted_parent_refuses_staging()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        string name = Path.Join(root.Path, "retired");
        Directory.CreateDirectory(name);
        using var directory = MoveNative.OpenUnix(Libc.AT_FDCWD, name, directory: true);
        Directory.Delete(name);
        using var unavailable = new SafeFileHandle(new IntPtr(-1), ownsHandle: false);

        Action identify = () => MoveNative.Identity(unavailable);
        Action stage = () => { using var file = MoveNative.CreateTemporary(directory, out _); };

        // Act, Assert
        identify.ShouldThrow<IOException>();
        stage.ShouldThrow<IOException>();
        Directory.EnumerateFileSystemEntries(root.Path).ShouldBeEmpty();
    }

    [LinuxFact]
    [UnsupportedOSPlatform("windows")]
    public void Cleanup_accepts_missing_files_and_preserves_a_directory_at_the_staging_name()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        using var directory = MoveNative.OpenUnix(Libc.AT_FDCWD, root.Path, directory: true);
        string existing = Path.Join(root.Path, "existing");
        Directory.CreateDirectory(existing);
        string marker = Path.Join(existing, "owner.txt");
        File.WriteAllText(marker, "retained");

        MoveNative.Remove(directory, "absent");
        Action remove = () => MoveNative.Remove(directory, "existing");

        // Act
        var refusal = remove.ShouldThrow<IOException>();

        // Assert
        refusal.Message.ShouldContain("Inspect existing", StringComparison.Ordinal);
        File.ReadAllText(marker).ShouldBe("retained");
        Directory.EnumerateFileSystemEntries(root.Path).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_new_directory_at_the_old_path_does_not_redirect_the_captured_publication()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            return; // WHY: Windows denies the directory rename, exercised by the creation-rule entry test.
        }

        using var root = new TemporaryDirectory();
        string working = Path.Join(root.Path, "working");
        string moved = Path.Join(root.Path, "prior");
        Directory.CreateDirectory(working);
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Join(working, "document.age"), "original", token);
        using var held = MoveDirectory.Open(root.Path, "working/document.age");
        Directory.Move(working, moved);
        Directory.CreateDirectory(working);
        await File.WriteAllTextAsync(Path.Join(working, "document.age"), "original", token);

        await held.ReplaceReviewed("document.age", Encoding.UTF8.GetBytes("original"), "saved", token);

        string reviewed = await File.ReadAllTextAsync(Path.Join(moved, "document.age"), token);

        // Act
        string incoming = await File.ReadAllTextAsync(Path.Join(working, "document.age"), token);

        // Assert
        reviewed.ShouldBe("saved");
        incoming.ShouldBe("original");
        Directory.EnumerateFiles(moved).ShouldHaveSingleItem();
        Directory.EnumerateFiles(working).ShouldHaveSingleItem();
    }
}
