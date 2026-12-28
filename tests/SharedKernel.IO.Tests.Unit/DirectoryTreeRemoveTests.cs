using System.Runtime.Versioning;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Verifies the removal of a tree whose entries resist an ordinary delete.</summary>
public sealed class DirectoryTreeRemoveTests : IDisposable
{
    private const UnixFileMode ReadOnlyDirectory = UnixFileMode.UserRead | UnixFileMode.UserExecute;
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private readonly TemporaryDirectory directory = new();

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();

    [Fact]
    public void A_tree_that_is_gone_already_leaves_nothing_and_does_not_throw()
    {
        // Act
        var left = DirectoryTree.Remove(Path.Join(directory.Path, "missing", "tree"));

        // Assert
        left.ShouldBeEmpty();
    }

    [Fact]
    public void Nested_directories_and_read_only_files_are_removed()
    {
        // Arrange
        var tree = Path.Join(directory.Path, "tree");
        var file = Path.Join(Directory.CreateDirectory(Path.Join(tree, "a", "b")).FullName, "file");
        File.WriteAllText(file, "content");
        File.SetAttributes(file, File.GetAttributes(file) | FileAttributes.ReadOnly);
        File.WriteAllText(Path.Join(tree, ".hidden"), "content");

        // Act
        var left = DirectoryTree.Remove(tree);

        // Assert
        left.ShouldBeEmpty();
        tree.ShouldNotExistAsDirectory();
    }

    [UnprivilegedUnixFact]
    [UnsupportedOSPlatform("windows")]
    public void Directories_that_nobody_may_change_or_read_are_removed()
    {
        // Arrange
        var tree = Path.Join(directory.Path, "tree");
        var locked = Directory.CreateDirectory(Path.Join(tree, "locked")).FullName;
        var sealedDirectory = Directory.CreateDirectory(Path.Join(locked, "sealed")).FullName;
        UnixFiles.Create(sealedDirectory, "file", UnixFileMode.None);
        File.SetUnixFileMode(sealedDirectory, UnixFileMode.None);
        File.SetUnixFileMode(locked, ReadOnlyDirectory);
        File.SetUnixFileMode(tree, ReadOnlyDirectory);

        // Act
        var left = DirectoryTree.Remove(tree);

        // Assert
        left.ShouldBeEmpty();
        tree.ShouldNotExistAsDirectory();
    }

    [SymbolicLinkFact]
    public void A_link_is_removed_and_its_target_outside_the_tree_survives()
    {
        // Arrange
        var outside = Directory.CreateDirectory(Path.Join(directory.Path, "outside")).FullName;
        var outsideFile = Path.Join(outside, "file");
        File.WriteAllText(outsideFile, "kept");
        var tree = Directory.CreateDirectory(Path.Join(directory.Path, "tree")).FullName;
        Directory.CreateSymbolicLink(Path.Join(tree, "directory-link"), outside);
        File.CreateSymbolicLink(Path.Join(tree, "file-link"), outsideFile);
        File.CreateSymbolicLink(Path.Join(tree, "dangling-link"), Path.Join(directory.Path, "nothing"));

        // Act
        var left = DirectoryTree.Remove(tree);

        // Assert
        left.ShouldBeEmpty();
        tree.ShouldNotExistAsDirectory();
        File.ReadAllText(outsideFile).ShouldBe("kept");
    }

    [UnprivilegedUnixFact]
    [UnsupportedOSPlatform("windows")]
    public void The_target_of_a_link_keeps_its_mode()
    {
        // Arrange
        var outside = Directory.CreateDirectory(Path.Join(directory.Path, "outside")).FullName;
        var outsideFile = UnixFiles.Create(outside, "file", UnixFileMode.UserRead);
        File.SetUnixFileMode(outside, ReadOnlyDirectory);
        var tree = Directory.CreateDirectory(Path.Join(directory.Path, "tree")).FullName;
        Directory.CreateSymbolicLink(Path.Join(tree, "directory-link"), outside);
        File.CreateSymbolicLink(Path.Join(tree, "file-link"), outsideFile);

        // Act
        var left = DirectoryTree.Remove(tree);

        // Assert
        var outsideMode = File.GetUnixFileMode(outside);
        var outsideFileMode = File.GetUnixFileMode(outsideFile);
        File.SetUnixFileMode(outside, OwnerOnly);
        left.ShouldBeEmpty();
        outsideMode.ShouldBe(ReadOnlyDirectory);
        outsideFileMode.ShouldBe(UnixFileMode.UserRead);
        outsideFile.ShouldExistAsFile();
    }

    [SymbolicLinkFact]
    public void A_link_as_the_tree_itself_is_removed_and_its_target_survives()
    {
        // Arrange
        var outside = Directory.CreateDirectory(Path.Join(directory.Path, "outside")).FullName;
        File.WriteAllText(Path.Join(outside, "file"), "kept");
        var link = Path.Join(directory.Path, "link");
        Directory.CreateSymbolicLink(link, outside);

        // Act
        var left = DirectoryTree.Remove(link);

        // Assert
        left.ShouldBeEmpty();
        Path.Exists(link).ShouldBeFalse();
        File.ReadAllText(Path.Join(outside, "file")).ShouldBe("kept");
    }

    [Fact]
    public void A_file_at_the_path_is_removed()
    {
        // Arrange
        var file = Path.Join(directory.Path, "file");
        File.WriteAllText(file, "content");

        // Act
        var left = DirectoryTree.Remove(file);

        // Assert
        left.ShouldBeEmpty();
        file.ShouldNotExistAsFile();
    }

    [UnprivilegedUnixFact]
    [UnsupportedOSPlatform("windows")]
    public void What_cannot_be_removed_is_returned_and_the_rest_is_removed()
    {
        // Arrange
        var parent = Directory.CreateDirectory(Path.Join(directory.Path, "parent")).FullName;
        var tree = Directory.CreateDirectory(Path.Join(parent, "tree")).FullName;
        File.WriteAllText(Path.Join(tree, "file"), "content");
        File.SetUnixFileMode(parent, ReadOnlyDirectory);

        // Act
        var left = DirectoryTree.Remove(tree);

        // Assert
        File.SetUnixFileMode(parent, OwnerOnly);
        left.ShouldBe([tree]);
        Directory.GetFileSystemEntries(tree).ShouldBeEmpty();
    }
}
