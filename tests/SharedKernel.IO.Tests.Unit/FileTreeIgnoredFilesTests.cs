namespace SharedKernel.IO.Tests.Unit;

/// <summary>Tests which entries the tree digest leaves out when a tool writes files into its own installation directory.</summary>
public sealed class FileTreeIgnoredFilesTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    /// <summary>Creates a tree with one installed file in a subdirectory.</summary>
    public FileTreeIgnoredFilesTests()
    {
        Directory.CreateDirectory(Path.Combine(_directory.Path, "logs"));
        File.WriteAllText(Path.Combine(_directory.Path, "tool.txt"), "tool");
    }

    private string Log => Path.Combine(_directory.Path, "logs", "log.txt");

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();

    [Fact]
    public async Task An_ignored_regular_file_contributes_nothing_to_the_digest()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var pin = await FileTree.Digest(_directory.Path, ct);
        await File.WriteAllTextAsync(Log, "started", ct);

        // Act
        var digest = await FileTree.Digest(_directory.Path, ["logs/log.txt"], ct);
        var matches = await FileTree.Matches(_directory.Path, pin, ["logs/log.txt"], ct);
        var matchesWithoutTheException = await FileTree.Matches(_directory.Path, pin, ct);

        // Assert
        digest.ShouldBe(pin);
        matches.ShouldBeTrue();
        matchesWithoutTheException.ShouldBeFalse();
    }

    [Theory]
    [InlineData("log.txt")]
    [InlineData("logs/LOG.TXT")]
    [InlineData("logs")]
    [InlineData("./logs/log.txt")]
    public async Task Only_the_exact_relative_path_is_ignored(string ignored)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var pin = await FileTree.Digest(_directory.Path, ct);
        await File.WriteAllTextAsync(Log, "started", ct);

        // Act
        var matches = await FileTree.Matches(_directory.Path, pin, [ignored], ct);

        // Assert
        matches.ShouldBeFalse();
    }

    [Fact]
    public async Task A_directory_at_an_ignored_path_is_recorded_with_its_content()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(Log);
        await File.WriteAllTextAsync(Path.Combine(Log, "nested"), "nested", ct);
        var complete = await FileTree.Digest(_directory.Path, ct);

        // Act
        var digest = await FileTree.Digest(_directory.Path, ["logs/log.txt"], ct);

        // Assert
        digest.ShouldBe(complete);
    }

    [SymbolicLinkTheory]
    [InlineData("../tool.txt")]
    [InlineData("missing")]
    public async Task A_link_at_an_ignored_path_is_recorded(string target)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        File.CreateSymbolicLink(Log, target);
        var complete = await FileTree.Digest(_directory.Path, ct);
        File.Delete(Log);
        var withoutLink = await FileTree.Digest(_directory.Path, ct);
        File.CreateSymbolicLink(Log, target);

        // Act
        var digest = await FileTree.Digest(_directory.Path, ["logs/log.txt"], ct);

        // Assert
        digest.ShouldBe(complete);
        string.Equals(digest, withoutLink, StringComparison.Ordinal).ShouldBeFalse();
    }

    [Fact]
    public async Task A_missing_list_of_ignored_files_is_rejected()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        Func<Task> digest = async () => await FileTree.Digest(_directory.Path, null!, ct);
        Func<Task> matches = async () => await FileTree.Matches(_directory.Path, new string('0', 64), null!, ct);

        // Act
        var digestError = await digest.ShouldThrow<ArgumentNullException>();
        var matchesError = await matches.ShouldThrow<ArgumentNullException>();

        // Assert
        digestError.ParamName.ShouldBe("ignoredFiles");
        matchesError.ParamName.ShouldBe("ignoredFiles");
    }
}
