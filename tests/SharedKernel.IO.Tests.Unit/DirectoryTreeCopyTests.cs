using System.Net.Sockets;
using System.Runtime.Versioning;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Verifies the copy of a tree that keeps links and modes.</summary>
public sealed class DirectoryTreeCopyTests : IDisposable
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private readonly TemporaryDirectory directory = new();

    private string Source => Path.Join(directory.Path, "source");

    private string Destination => Path.Join(directory.Path, "parent", "destination");

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();

    [Fact]
    public void Files_and_nested_directories_are_copied_and_missing_parents_are_created()
    {
        // Arrange
        Directory.CreateDirectory(Path.Join(Source, "a", "b"));
        Directory.CreateDirectory(Path.Join(Source, "empty"));
        File.WriteAllText(Path.Join(Source, "top"), "top");
        File.WriteAllText(Path.Join(Source, "a", "b", ".hidden"), "nested");

        // Act
        DirectoryTree.Copy(Source, Destination, TestContext.Current.CancellationToken);

        // Assert
        File.ReadAllText(Path.Join(Destination, "top")).ShouldBe("top");
        File.ReadAllText(Path.Join(Destination, "a", "b", ".hidden")).ShouldBe("nested");
        Path.Join(Destination, "empty").ShouldExistAsDirectory();
        File.ReadAllText(Path.Join(Source, "top")).ShouldBe("top");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public void Files_and_directories_keep_their_modes()
    {
        // Arrange
        const UnixFileMode script = OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.GroupExecute;
        const UnixFileMode readOnlyDirectory = UnixFileMode.UserRead | UnixFileMode.UserExecute;
        var nested = Directory.CreateDirectory(Path.Join(Source, "nested")).FullName;
        UnixFiles.Create(Source, "script", script);
        UnixFiles.Create(nested, "secret", UnixFileMode.UserRead);
        File.SetUnixFileMode(nested, readOnlyDirectory);
        File.SetUnixFileMode(Source, OwnerOnly | UnixFileMode.OtherExecute);

        // Act
        DirectoryTree.Copy(Source, Destination, TestContext.Current.CancellationToken);

        // Assert
        var copiedNested = Path.Join(Destination, "nested");
        UnixFileMode[] modes =
        [
            File.GetUnixFileMode(Destination), File.GetUnixFileMode(Path.Join(Destination, "script")),
            File.GetUnixFileMode(copiedNested), File.GetUnixFileMode(Path.Join(copiedNested, "secret")),
        ];
        File.SetUnixFileMode(nested, OwnerOnly);
        File.SetUnixFileMode(copiedNested, OwnerOnly);
        modes.ShouldBe([OwnerOnly | UnixFileMode.OtherExecute, script, readOnlyDirectory, UnixFileMode.UserRead]);
    }

    [SymbolicLinkFact]
    public void File_and_directory_links_are_copied_as_links_with_their_targets_as_written()
    {
        // Arrange
        var outside = Directory.CreateDirectory(Path.Join(directory.Path, "outside")).FullName;
        Directory.CreateDirectory(Path.Join(Source, "real"));
        File.WriteAllText(Path.Join(Source, "real", "file"), "content");
        File.CreateSymbolicLink(Path.Join(Source, "file-link"), Path.Join("real", "file"));
        Directory.CreateSymbolicLink(Path.Join(Source, "directory-link"), "real");
        Directory.CreateSymbolicLink(Path.Join(Source, "outside-link"), outside);
        File.CreateSymbolicLink(Path.Join(Source, "dangling-link"), "nothing");

        // Act
        DirectoryTree.Copy(Source, Destination, TestContext.Current.CancellationToken);

        // Assert
        new FileInfo(Path.Join(Destination, "file-link")).LinkTarget.ShouldBe(Path.Join("real", "file"));
        new DirectoryInfo(Path.Join(Destination, "directory-link")).LinkTarget.ShouldBe("real");
        new DirectoryInfo(Path.Join(Destination, "outside-link")).LinkTarget.ShouldBe(outside);
        new FileInfo(Path.Join(Destination, "dangling-link")).LinkTarget.ShouldBe("nothing");
        File.ReadAllText(Path.Join(Destination, "directory-link", "file")).ShouldBe("content");
        Directory.GetFileSystemEntries(outside).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("inside")]
    [InlineData("a/b")]
    public void A_destination_in_the_source_is_refused(string relative)
    {
        // Arrange
        Directory.CreateDirectory(Source);
        var destination = Path.Join(Source, relative);
        Action copy = () => DirectoryTree.Copy(Source, destination, TestContext.Current.CancellationToken);

        // Act
        var exception = copy.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("destination");
        Directory.GetFileSystemEntries(Source).ShouldBeEmpty();
    }

    [SymbolicLinkFact]
    public void A_destination_that_reaches_the_source_through_a_link_is_refused()
    {
        // Arrange
        Directory.CreateDirectory(Source);
        var link = Path.Join(directory.Path, "link");
        Directory.CreateSymbolicLink(link, Source);
        Action copy = () => DirectoryTree.Copy(Source, Path.Join(link, "inside"), TestContext.Current.CancellationToken);

        // Act
        var exception = copy.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("destination");
        Directory.GetFileSystemEntries(Source).ShouldBeEmpty();
    }

    [Fact]
    public void A_sibling_whose_name_starts_with_the_name_of_the_source_is_a_valid_destination()
    {
        // Arrange
        Directory.CreateDirectory(Source);
        File.WriteAllText(Path.Join(Source, "file"), "content");

        // Act
        DirectoryTree.Copy(Source, Source + "-copy", TestContext.Current.CancellationToken);

        // Assert
        File.ReadAllText(Path.Join(Source + "-copy", "file")).ShouldBe("content");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_existing_destination_is_refused_and_stays_as_it_is(bool file)
    {
        // Arrange
        Directory.CreateDirectory(Source);
        File.WriteAllText(Path.Join(Source, "file"), "content");
        var destination = Path.Join(directory.Path, "destination");
        if (file)
        {
            File.WriteAllText(destination, "existing");
        }
        else
        {
            Directory.CreateDirectory(destination);
        }

        Action copy = () => DirectoryTree.Copy(Source, destination, TestContext.Current.CancellationToken);

        // Act
        var exception = copy.ShouldThrow<IOException>();

        // Assert
        exception.Message.ShouldContain(destination, StringComparison.Ordinal);
        if (file)
        {
            File.ReadAllText(destination).ShouldBe("existing");
        }
        else
        {
            Directory.GetFileSystemEntries(destination).ShouldBeEmpty();
        }
    }

    [Fact]
    public void A_missing_source_is_reported_and_no_destination_is_created()
    {
        // Arrange
        Action copy = () => DirectoryTree.Copy(Source, Destination, TestContext.Current.CancellationToken);

        // Act
        var exception = copy.ShouldThrow<DirectoryNotFoundException>();

        // Assert
        exception.Message.ShouldContain(Source, StringComparison.Ordinal);
        Destination.ShouldNotExistAsDirectory();
    }

    [Fact]
    public void A_cancelled_copy_stops()
    {
        // Arrange
        Directory.CreateDirectory(Source);
        File.WriteAllText(Path.Join(Source, "file"), "content");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Action copy = () => DirectoryTree.Copy(Source, Destination, cancellation.Token);

        // Act, Assert
        copy.ShouldThrow<OperationCanceledException>();
    }

    [LinuxFact]
    public void An_entry_that_is_neither_a_file_a_directory_nor_a_link_is_refused()
    {
        // Arrange
        Directory.CreateDirectory(Source);
        var socketPath = Path.Join(Source, "socket");
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        socket.Bind(new UnixDomainSocketEndPoint(socketPath));
        Action copy = () => DirectoryTree.Copy(Source, Destination, TestContext.Current.CancellationToken);

        // Act
        var exception = copy.ShouldThrow<IOException>();

        // Assert
        exception.Message.ShouldContain(socketPath, StringComparison.Ordinal);
    }
}
