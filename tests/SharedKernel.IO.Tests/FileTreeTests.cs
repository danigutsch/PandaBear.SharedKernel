using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.IO.Tests;

/// <summary>Tests the tree digest, the offline tree check and the replacement of an installed directory.</summary>
public sealed class FileTreeTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();

    [Fact]
    public async Task Digest_covers_paths_contents_and_directories_in_ordinal_order()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var root = Path.Combine(_directory.Path, "tree");
        Directory.CreateDirectory(Path.Combine(root, "b", "empty"));
        await File.WriteAllTextAsync(Path.Combine(root, "b", "file.txt"), "content", ct);
        await File.WriteAllTextAsync(Path.Combine(root, "a.txt"), "first", ct);
        var first = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("first")));
        var content = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("content")));
        var listing = Encoding.UTF8.GetBytes($"a.txt\0file {first}\0b\0directory\0b/empty\0directory\0b/file.txt\0file {content}\0");

        // Act
        var digest = await FileTree.Digest(root, ct);
        var matchesLowercasePin = await FileTree.Matches(root, Convert.ToHexStringLower(SHA256.HashData(listing)), ct);

        // Assert
        digest.ShouldBe(Convert.ToHexString(SHA256.HashData(listing)));
        matchesLowercasePin.ShouldBeTrue();
    }

    [Fact]
    public async Task Changed_added_and_removed_entries_change_the_digest()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var root = Path.Combine(_directory.Path, "tree");
        Directory.CreateDirectory(root);
        var file = Path.Combine(root, "file.txt");
        await File.WriteAllTextAsync(file, "content", ct);
        var pin = await FileTree.Digest(root, ct);

        // Act
        await File.WriteAllTextAsync(file, "changed", ct);
        var changed = await FileTree.Matches(root, pin, ct);
        await File.WriteAllTextAsync(file, "content", ct);
        Directory.CreateDirectory(Path.Combine(root, "extra"));
        var added = await FileTree.Matches(root, pin, ct);
        Directory.Delete(Path.Combine(root, "extra"));
        var restored = await FileTree.Matches(root, pin, ct);
        File.Delete(file);
        var removed = await FileTree.Matches(root, pin, ct);

        // Assert
        changed.ShouldBeFalse();
        added.ShouldBeFalse();
        restored.ShouldBeTrue();
        removed.ShouldBeFalse();
    }

    [Fact]
    public async Task Execute_permission_of_the_owner_is_part_of_the_digest()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var root = Path.Combine(_directory.Path, "tree");
        Directory.CreateDirectory(root);
        var file = Path.Combine(root, "run.sh");
        await File.WriteAllTextAsync(file, "#!/bin/sh", ct);
        var plain = await FileTree.Digest(root, ct);

        // Act
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var executable = await FileTree.Digest(root, ct);

        // Assert
        string.Equals(executable, plain, StringComparison.Ordinal).ShouldBe(OperatingSystem.IsWindows());
    }

    [Fact(SkipType = typeof(FileSystemProbes), SkipUnless = nameof(FileSystemProbes.CanCreateSymbolicLinks), Skip = "This system does not let the test create symbolic links.")]
    public async Task Links_are_recorded_by_target_and_never_followed()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var outside = Path.Combine(_directory.Path, "outside");
        Directory.CreateDirectory(outside);
        await File.WriteAllTextAsync(Path.Combine(outside, "secret"), "one", ct);
        var root = Path.Combine(_directory.Path, "tree");
        Directory.CreateDirectory(root);
        Directory.CreateSymbolicLink(Path.Combine(root, "link"), outside);
        var expected = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"link\0link {outside}\0")));
        var linkedRoot = Path.Combine(_directory.Path, "alias");
        Directory.CreateSymbolicLink(linkedRoot, root);

        // Act
        var digest = await FileTree.Digest(root, ct);
        await File.WriteAllTextAsync(Path.Combine(outside, "secret"), "two", ct);
        var afterTargetChanged = await FileTree.Digest(root, ct);
        var linkedRootMatches = await FileTree.Matches(linkedRoot, expected, ct);

        // Assert
        digest.ShouldBe(expected);
        afterTargetChanged.ShouldBe(expected);
        linkedRootMatches.ShouldBeFalse();
    }

    [Fact]
    public async Task Missing_directory_does_not_match_and_has_no_digest()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var root = Path.Combine(_directory.Path, "absent");
        Func<Task> digest = () => FileTree.Digest(root, ct);

        // Act
        var matches = await FileTree.Matches(root, new string('0', 64), ct);

        // Assert
        matches.ShouldBeFalse();
        await digest.ShouldThrow<DirectoryNotFoundException>();
    }

    [Fact]
    public async Task Staged_tree_replaces_the_target_and_the_previous_tree_is_returned()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Combine(_directory.Path, "share", "tool");
        var first = Path.Combine(_directory.Path, "stage-1");
        var second = Path.Combine(_directory.Path, "stage-2");
        Directory.CreateDirectory(first);
        Directory.CreateDirectory(second);
        await File.WriteAllTextAsync(Path.Combine(first, "version"), "1", ct);
        await File.WriteAllTextAsync(Path.Combine(second, "version"), "2", ct);

        // Act
        var none = FileTree.Replace(first, target);
        var previous = FileTree.Replace(second, target + Path.DirectorySeparatorChar);
        var installed = await File.ReadAllTextAsync(Path.Combine(target, "version"), ct);
        var kept = await File.ReadAllTextAsync(Path.Combine(previous.ShouldNotBeNull(), "version"), ct);

        // Assert
        none.ShouldBeNull();
        Path.GetFileName(previous).ShouldStartWith("tool.previous-", StringComparison.Ordinal);
        Path.GetDirectoryName(previous).ShouldBe(Path.GetDirectoryName(target));
        installed.ShouldBe("2");
        kept.ShouldBe("1");
        Directory.Exists(first).ShouldBeFalse();
        Directory.Exists(second).ShouldBeFalse();
    }

    [Fact]
    public async Task Missing_staged_tree_leaves_the_target_in_place()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Combine(_directory.Path, "tool");
        Directory.CreateDirectory(target);
        await File.WriteAllTextAsync(Path.Combine(target, "version"), "1", ct);
        Action replace = () => FileTree.Replace(Path.Combine(_directory.Path, "absent"), target);

        // Act
        replace.ShouldThrow<DirectoryNotFoundException>();
        var kept = await File.ReadAllTextAsync(Path.Combine(target, "version"), ct);

        // Assert
        kept.ShouldBe("1");
        Directory.GetDirectories(_directory.Path).ShouldBe([target]);
    }

    [Fact]
    public async Task Failed_move_puts_the_previous_tree_back()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Combine(_directory.Path, "tool");
        Directory.CreateDirectory(target);
        await File.WriteAllTextAsync(Path.Combine(target, "version"), "1", ct);
        var staged = Path.Combine(target, "stage");
        Directory.CreateDirectory(staged);
        Action replace = () => FileTree.Replace(staged, target);

        // Act
        replace.ShouldThrow<DirectoryNotFoundException>();
        var kept = await File.ReadAllTextAsync(Path.Combine(target, "version"), ct);

        // Assert
        kept.ShouldBe("1");
        Directory.GetDirectories(_directory.Path).ShouldBe([target]);
        Directory.Exists(staged).ShouldBeTrue();
    }

    [Fact]
    public async Task Replacement_interrupted_after_the_target_moved_aside_is_reported_and_repaired()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Combine(_directory.Path, "tool");
        var staged = Path.Combine(_directory.Path, "stage");
        Directory.CreateDirectory(staged);
        await File.WriteAllTextAsync(Path.Combine(staged, "version"), "2", ct);
        var pin = await FileTree.Digest(staged, ct);
        var aside = target + ".previous-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(aside);
        await File.WriteAllTextAsync(Path.Combine(aside, "version"), "1", ct);

        // Act
        var beforeRepair = await FileTree.Matches(target, pin, ct);
        var previous = FileTree.Replace(staged, target);
        var afterRepair = await FileTree.Matches(target, pin, ct);
        var leftAside = await File.ReadAllTextAsync(Path.Combine(aside, "version"), ct);

        // Assert
        beforeRepair.ShouldBeFalse();
        previous.ShouldBeNull();
        afterRepair.ShouldBeTrue();
        leftAside.ShouldBe("1");
    }

    [Fact]
    public async Task Arguments_are_validated()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Func<Task> digestWithoutRoot = () => FileTree.Digest("", ct);
        Func<Task> matchesWithoutRoot = () => FileTree.Matches("", new string('0', 64), ct);
        Func<Task> matchesWithShortPin = () => FileTree.Matches(_directory.Path, "abc", ct);
        Action replaceWithoutStage = () => FileTree.Replace("", _directory.Path);
        Action replaceWithoutTarget = () => FileTree.Replace(_directory.Path, "");

        // Act
        var pinError = await matchesWithShortPin.ShouldThrow<ArgumentException>();
        await digestWithoutRoot.ShouldThrow<ArgumentException>();
        await matchesWithoutRoot.ShouldThrow<ArgumentException>();
        replaceWithoutStage.ShouldThrow<ArgumentException>();
        replaceWithoutTarget.ShouldThrow<ArgumentException>();

        // Assert
        pinError.ParamName.ShouldBe("sha256");
    }
}
