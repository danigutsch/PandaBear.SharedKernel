using System.Formats.Tar;
using System.Text;

namespace SharedKernel.IO.Tests;

/// <summary>Tests bounded reads of one archive member and confined extraction of a whole archive.</summary>
public sealed class TarContentTests : IDisposable
{
    private const string LinksUnavailable = "This system does not let the test create symbolic links.";

    private readonly TemporaryDirectory _directory = new();

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();

    [Fact]
    public async Task Named_member_is_copied_without_the_other_entries()
    {
        // Act
        var copied = await TarFixture.CopyFile(
            "tool-1.0/bin/tool", 6, TestContext.Current.CancellationToken, new("tool-1.0/README.md", "readme"), new("tool-1.0/bin/tool", "binary", Executable: true));

        // Assert
        Encoding.UTF8.GetString(copied).ShouldBe("binary");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Single_file_archive_rejects_an_unexpected_entry_before_or_after_the_member(bool extraFirst)
    {
        // Arrange
        var expected = new TarEntrySpec("tool", "binary");
        var extra = new TarEntrySpec("readme", "unrequested");

        // Act
        Func<Task> read = async () =>
        {
            using var archive = TarFixture.Create(extraFirst ? [extra, expected] : [expected, extra]);
            await TarContent.ReadSingleFile(archive, "tool", 6, TestContext.Current.CancellationToken);
        };

        // Assert
        await read.ShouldThrow<InvalidDataException>();
    }

    [Fact]
    public async Task Member_over_the_limit_is_rejected_before_anything_is_written()
    {
        // Arrange
        Func<Task> copy = () => TarFixture.CopyFile("tool", 5, TestContext.Current.CancellationToken, new TarEntrySpec("tool", "binary"));

        // Act
        var exception = await copy.ShouldThrow<InvalidDataException>();
        var written = await TarFixture.WrittenBeforeRejection("tool", 5, TestContext.Current.CancellationToken, new TarEntrySpec("tool", "binary"));

        // Assert
        exception.Message.ShouldContain("larger than 5 bytes", StringComparison.Ordinal);
        written.ShouldBe(0);
    }

    [Fact]
    public async Task Missing_member_is_rejected()
    {
        // Arrange
        Func<Task> copy = () => TarFixture.CopyFile("bin/tool", 16, TestContext.Current.CancellationToken, new TarEntrySpec("other", "content"));

        // Act
        var exception = await copy.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldContain("no entry bin/tool", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Member_that_is_a_link_is_rejected()
    {
        // Arrange
        Func<Task> copy = () => TarFixture.CopyFile(
            "tool", 16, TestContext.Current.CancellationToken, new TarEntrySpec("tool", Type: TarEntryType.SymbolicLink, LinkName: "/bin/sh"));

        // Act
        var exception = await copy.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldContain("single regular file", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Member_that_appears_twice_is_rejected()
    {
        // Arrange
        Func<Task> copy = () => TarFixture.CopyFile("tool", 16, TestContext.Current.CancellationToken, new("tool", "first"), new("tool", "second"));

        // Act
        var exception = await copy.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldContain("single regular file", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bytes_that_are_not_an_archive_are_rejected()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Func<Task> copy = async () =>
        {
            using var archive = new MemoryStream([.. Enumerable.Repeat((byte)0x5A, 2048)]);
            await TarContent.CopyFile(archive, "tool", Stream.Null, 16, ct);
        };

        // Act & Assert
        await copy.ShouldThrow<InvalidDataException>();
    }

    [Fact]
    public async Task Tree_is_extracted_with_stripped_segments_and_execute_permissions()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Combine(_directory.Path, "tree");

        // Act
        await TarFixture.Extract(
            target,
            new TarExtraction(1024, 8) { StripComponents = 1, Root = "release-1.0" },
            ct,
            new("release-1.0/", Type: TarEntryType.Directory),
            new("release-1.0/bin/run.sh", "#!/bin/sh", Executable: true),
            new("release-1.0/share/empty/", Type: TarEntryType.Directory),
            new("release-1.0/share/readme.txt", "read me"));
        var readme = await File.ReadAllTextAsync(Path.Combine(target, "share", "readme.txt"), ct);

        // Assert
        TarFixture.Paths(target).ShouldBe(["bin", "bin/run.sh", "share", "share/empty", "share/readme.txt"]);
        readme.ShouldBe("read me");
        if (!OperatingSystem.IsWindows())
        {
            const UnixFileMode Plain = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
            File.GetUnixFileMode(Path.Combine(target, "share", "readme.txt")).ShouldBe(Plain);
            File.GetUnixFileMode(Path.Combine(target, "bin", "run.sh"))
                .ShouldBe(Plain | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
        }
    }

    [Theory]
    [InlineData("./release/docs/readme", 0, "release/docs/readme")]
    [InlineData("./release/docs/readme", 1, "release/docs/readme")]
    [InlineData("./release/docs/readme", 2, "docs/readme")]
    [InlineData("././release/docs/readme", 1, "release/docs/readme")]
    [InlineData("././release/docs/readme", 2, "release/docs/readme")]
    [InlineData("././release/docs/readme", 3, "docs/readme")]
    public async Task Leading_current_directory_components_count_toward_the_strip_depth(string name, int depth, string expected)
    {
        // Arrange
        var target = Path.Combine(_directory.Path, "tree");
        var ct = TestContext.Current.CancellationToken;

        // Act
        await TarFixture.Extract(target, new TarExtraction(16, 3) { StripComponents = depth, Root = "release" }, ct,
            new("./", Type: TarEntryType.Directory), new("././", Type: TarEntryType.Directory), new(name, "content"));
        var content = await File.ReadAllTextAsync(Path.Combine(target, expected), ct);

        // Assert
        content.ShouldBe("content");
    }

    [Theory]
    [InlineData(".")]
    [InlineData("./.")]
    [InlineData("../escape")]
    [InlineData("/escape")]
    [InlineData("tree/../../escape")]
    [InlineData("tree/./file")]
    [InlineData("tree//file")]
    [InlineData("tree\\file")]
    [InlineData("C:file")]
    [InlineData("other/file")]
    [InlineData("./other/file")]
    public async Task Entry_with_an_unsafe_path_is_rejected_and_nothing_leaves_the_directory(string name)
    {
        // Arrange
        var target = Path.Combine(_directory.Path, "tree");
        Func<Task> extract = () => TarFixture.Extract(
            target, new TarExtraction(1024, 8) { Root = "tree" }, TestContext.Current.CancellationToken, new TarEntrySpec(name, "content"));

        // Act
        var exception = await extract.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldContain("unsafe path", StringComparison.Ordinal);
        TarFixture.Paths(_directory.Path).ShouldBe(["tree"]);
    }

    [Fact]
    public async Task Archive_that_expands_over_the_byte_limit_is_rejected_before_the_file_is_written()
    {
        // Arrange
        var target = Path.Combine(_directory.Path, "tree");
        Func<Task> extract = () => TarFixture.Extract(
            target, new TarExtraction(10, 8), TestContext.Current.CancellationToken, new("a", "12345"), new("b", "678901"));

        // Act
        var exception = await extract.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldContain("more than 10 bytes", StringComparison.Ordinal);
        TarFixture.Paths(target).ShouldBe(["a"]);
    }

    [Fact]
    public async Task Archive_with_more_entries_than_the_limit_is_rejected()
    {
        // Arrange
        var target = Path.Combine(_directory.Path, "tree");
        Func<Task> extract = () => TarFixture.Extract(
            target, new TarExtraction(10, 2), TestContext.Current.CancellationToken, new("a", ""), new("b", ""), new("c", ""));

        // Act
        var exception = await extract.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldContain("more than 2 entries", StringComparison.Ordinal);
        TarFixture.Paths(target).ShouldBe(["a", "b"]);
    }

    [Theory]
    [InlineData(TarEntryType.SymbolicLink, false)]
    [InlineData(TarEntryType.HardLink, false)]
    [InlineData(TarEntryType.Fifo, false)]
    [InlineData(TarEntryType.HardLink, true)]
    [InlineData(TarEntryType.Fifo, true)]
    public async Task Links_and_special_entries_are_rejected(TarEntryType type, bool symbolicLinks)
    {
        // Arrange
        var target = Path.Combine(_directory.Path, "tree");
        Func<Task> extract = () => TarFixture.Extract(
            target,
            new TarExtraction(1024, 8) { SymbolicLinks = symbolicLinks },
            TestContext.Current.CancellationToken,
            new("file", "content"),
            new("entry", Type: type, LinkName: type is TarEntryType.Fifo ? null : "file"));

        // Act
        var exception = await extract.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldContain("not a regular file or a directory", StringComparison.Ordinal);
        TarFixture.Paths(target).ShouldBe(["file"]);
    }

    [Fact(SkipType = typeof(FileSystemProbes), SkipUnless = nameof(FileSystemProbes.CanCreateSymbolicLinks), Skip = LinksUnavailable)]
    public async Task Allowed_link_that_stays_inside_the_directory_is_extracted_as_a_link()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Combine(_directory.Path, "tree");

        // Act
        await TarFixture.Extract(
            target,
            new TarExtraction(1024, 8) { SymbolicLinks = true },
            ct,
            new("lib/tool.js", "tool"),
            new("bin/tool", Type: TarEntryType.SymbolicLink, LinkName: "../lib/tool.js"));
        var throughLink = await File.ReadAllTextAsync(Path.Combine(target, "bin", "tool"), ct);

        // Assert
        new FileInfo(Path.Combine(target, "bin", "tool")).LinkTarget.ShouldBe("../lib/tool.js");
        throughLink.ShouldBe("tool");
    }

    [Theory]
    [InlineData("/etc/passwd", "unsafe target")]
    [InlineData("../outside", "leaves the extraction directory")]
    [InlineData("sub/../../outside", "leaves the extraction directory")]
    [InlineData("./file", "unsafe target")]
    public async Task Allowed_link_whose_target_leaves_the_directory_is_rejected(string linkName, string reason)
    {
        // Arrange
        var target = Path.Combine(_directory.Path, "tree");
        Func<Task> extract = () => TarFixture.Extract(
            target,
            new TarExtraction(1024, 8) { SymbolicLinks = true },
            TestContext.Current.CancellationToken,
            new("file", "content"),
            new("link", Type: TarEntryType.SymbolicLink, LinkName: linkName));

        // Act
        var exception = await extract.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldContain(reason, StringComparison.Ordinal);
        TarFixture.Paths(target).ShouldBe(["file"]);
    }

    [Fact(SkipType = typeof(FileSystemProbes), SkipUnless = nameof(FileSystemProbes.CanCreateSymbolicLinks), Skip = LinksUnavailable)]
    public async Task Entry_below_a_link_is_rejected()
    {
        // Arrange
        var target = Path.Combine(_directory.Path, "tree");
        Func<Task> extract = () => TarFixture.Extract(
            target,
            new TarExtraction(1024, 8) { SymbolicLinks = true },
            TestContext.Current.CancellationToken,
            new("real/", Type: TarEntryType.Directory),
            new("alias", Type: TarEntryType.SymbolicLink, LinkName: "real"),
            new("alias/file", "content"));

        // Act
        var exception = await extract.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldContain("below a link", StringComparison.Ordinal);
        TarFixture.Paths(target).ShouldBe(["alias", "real"]);
    }

    [Theory(SkipType = typeof(FileSystemProbes), SkipUnless = nameof(FileSystemProbes.CanCreateSymbolicLinks), Skip = LinksUnavailable)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Link_that_would_leave_the_directory_through_another_link_is_rejected(bool crossedLinkComesFirst)
    {
        // Arrange
        var target = Path.Combine(_directory.Path, "tree");
        TarEntrySpec toRoot = new("sub/up", Type: TarEntryType.SymbolicLink, LinkName: "..");
        TarEntrySpec throughIt = new("escape", Type: TarEntryType.SymbolicLink, LinkName: "sub/up/..");
        Func<Task> extract = () => TarFixture.Extract(
            target,
            new TarExtraction(1024, 8) { SymbolicLinks = true },
            TestContext.Current.CancellationToken,
            new("sub/", Type: TarEntryType.Directory),
            crossedLinkComesFirst ? toRoot : throughIt,
            crossedLinkComesFirst ? throughIt : toRoot);

        // Act
        var exception = await extract.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldContain("passes through another link", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Repeated_path_is_rejected_and_the_first_file_is_kept()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Combine(_directory.Path, "tree");
        Func<Task> extract = () => TarFixture.Extract(target, new TarExtraction(1024, 8), ct, new("file", "first"), new("file", "second"));

        // Act
        var exception = await extract.ShouldThrow<InvalidDataException>();
        var kept = await File.ReadAllTextAsync(Path.Combine(target, "file"), ct);

        // Assert
        exception.Message.ShouldContain("repeats a path", StringComparison.Ordinal);
        kept.ShouldBe("first");
    }

    [Fact]
    public async Task Directory_that_already_holds_entries_is_refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Combine(_directory.Path, "existing"), "kept", ct);
        Func<Task> extract = () => TarFixture.Extract(_directory.Path, new TarExtraction(1024, 8), ct, new TarEntrySpec("file", "content"));

        // Act
        var exception = await extract.ShouldThrow<IOException>();

        // Assert
        exception.Message.ShouldContain("not empty", StringComparison.Ordinal);
        TarFixture.Paths(_directory.Path).ShouldBe(["existing"]);
    }

    [Fact]
    public async Task Arguments_are_validated()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Combine(_directory.Path, "tree");
        Func<Task> withoutArchive = () => TarContent.Extract(null!, target, new TarExtraction(1, 1), ct);
        Func<Task> withoutDirectory = () => TarFixture.Extract("", new TarExtraction(1, 1), ct);
        Func<Task> withoutOptions = () => TarFixture.Extract(target, null!, ct);
        Func<Task> negativeBytes = () => TarFixture.Extract(target, new TarExtraction(-1, 1), ct);
        Func<Task> negativeEntries = () => TarFixture.Extract(target, new TarExtraction(1, -1), ct);
        Func<Task> negativeStrip = () => TarFixture.Extract(target, new TarExtraction(1, 1) { StripComponents = -1 }, ct);
        Func<Task> withoutMember = () => TarFixture.CopyFile("", 1, ct);
        Func<Task> withoutDestination = () => TarContent.CopyFile(Stream.Null, "tool", null!, 1, ct);
        Func<Task> withoutSource = () => TarContent.CopyFile(null!, "tool", Stream.Null, 1, ct);
        Func<Task> negativeLimit = () => TarFixture.CopyFile("tool", -1, ct);

        // Act & Assert
        await withoutArchive.ShouldThrow<ArgumentNullException>();
        await withoutDirectory.ShouldThrow<ArgumentException>();
        await withoutOptions.ShouldThrow<ArgumentNullException>();
        await negativeBytes.ShouldThrow<ArgumentOutOfRangeException>();
        await negativeEntries.ShouldThrow<ArgumentOutOfRangeException>();
        await negativeStrip.ShouldThrow<ArgumentOutOfRangeException>();
        await withoutMember.ShouldThrow<ArgumentException>();
        await withoutDestination.ShouldThrow<ArgumentNullException>();
        await withoutSource.ShouldThrow<ArgumentNullException>();
        await negativeLimit.ShouldThrow<ArgumentOutOfRangeException>();
        Directory.Exists(target).ShouldBeFalse();
    }
}
