using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Secrets.Tests;

/// <summary>Tests that a new version replaces an encrypted file atomically and only when the file is unchanged.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class EncryptedFileReplacementTests
{
    [Fact]
    public async Task The_new_version_replaces_the_file_and_leaves_no_temporary_file()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var file = Path.Combine(directory.Path, "app.sops.yaml");
        await File.WriteAllTextAsync(file, "old", TestContext.Current.CancellationToken);

        // Act
        await EncryptedFileReplacement.Replace(file, Encoding.UTF8.GetBytes("old"), "new", TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        // Assert
        var content = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
        content.ShouldBe("new");
        Directory.EnumerateFiles(directory.Path).ShouldHaveSingleItem().ShouldBe(file);
    }

    [Fact]
    public async Task A_file_that_changed_since_it_was_read_is_not_replaced()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var file = Path.Combine(directory.Path, "app.sops.yaml");
        await File.WriteAllTextAsync(file, "changed by someone else", TestContext.Current.CancellationToken);

        // Act
        var replace = () => EncryptedFileReplacement.Replace(file, Encoding.UTF8.GetBytes("old"), "new", TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        // Assert
        var exception = await replace.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldBe("The file changed while the operation ran; nothing was written. Run it again.");
        var content = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
        content.ShouldBe("changed by someone else");
        Directory.EnumerateFiles(directory.Path).ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancellation_before_publication_preserves_the_current_file(bool competingWriter)
    {
        using var directory = new TemporaryDirectory();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var file = Path.Combine(directory.Path, "vault.age");
        await File.WriteAllTextAsync(file, "old", cancellation.Token);

        var replace = () => EncryptedFileReplacement.Replace(
            file, "old"u8.ToArray(), "new", TimeSpan.FromSeconds(5), () =>
            {
                if (competingWriter)
                {
                    File.WriteAllText(file, "writer");
                }

                cancellation.Cancel();
            }, cancellation.Token);

        await replace.ShouldThrowAssignableTo<OperationCanceledException>();
        var current = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
        current.ShouldBe(competingWriter ? "writer" : "old");
        Directory.EnumerateFiles(directory.Path).ShouldHaveSingleItem();
    }

    [Fact(SkipType = typeof(MemoryFileSystem), SkipUnless = nameof(MemoryFileSystem.UnixFileModes), Skip = "Unix file modes only.")]
    [UnsupportedOSPlatform("windows")]
    public async Task The_new_version_keeps_the_mode_of_the_file_it_replaces()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var file = Path.Combine(directory.Path, "app.sops.yaml");
        await File.WriteAllTextAsync(file, "old", TestContext.Current.CancellationToken);
        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);

        // Act
        await EncryptedFileReplacement.Replace(file, Encoding.UTF8.GetBytes("old"), "new", TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        // Assert
        File.GetUnixFileMode(file).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    [Fact(SkipType = typeof(MemoryFileSystem), SkipUnless = nameof(MemoryFileSystem.UnixFileModes), Skip = "Unix file modes only.")]
    [UnsupportedOSPlatform("windows")]
    public async Task A_mode_that_the_umask_would_narrow_survives_the_replacement()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var file = Path.Combine(directory.Path, "app.sops.yaml");
        await File.WriteAllTextAsync(file, "old", TestContext.Current.CancellationToken);
        const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite;
        File.SetUnixFileMode(file, mode);

        // Act
        await EncryptedFileReplacement.Replace(file, Encoding.UTF8.GetBytes("old"), "new", TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        // Assert
        File.GetUnixFileMode(file).ShouldBe(mode);
    }

    [Fact(SkipType = typeof(MemoryFileSystem), SkipUnless = nameof(MemoryFileSystem.Linux), Skip = "The atomic exchange is Linux only.")]
    public async Task A_version_renamed_into_place_just_before_the_swap_is_kept()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var file = Path.Combine(directory.Path, "app.sops.yaml");
        await File.WriteAllTextAsync(file, "old", TestContext.Current.CancellationToken);
        var theirs = Path.Combine(directory.Path, "theirs.tmp");

        // Act
        var replace = () => EncryptedFileReplacement.Replace(
            file,
            Encoding.UTF8.GetBytes("old"),
            "new",
            TimeSpan.FromSeconds(5),
            () =>
            {
                File.WriteAllText(theirs, "theirs");
                File.Move(theirs, file, overwrite: true);
            },
            TestContext.Current.CancellationToken);

        // Assert
        await replace.ShouldThrow<InvalidOperationException>();
        var content = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
        content.ShouldBe("theirs");
        Directory.EnumerateFiles(directory.Path).ShouldHaveSingleItem();
    }

    [Fact(SkipType = typeof(MemoryFileSystem), SkipUnless = nameof(MemoryFileSystem.Linux), Skip = "The atomic exchange is Linux only.")]
    public async Task A_version_written_in_place_just_before_the_swap_is_kept()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var file = Path.Combine(directory.Path, "app.sops.yaml");
        await File.WriteAllTextAsync(file, "old", TestContext.Current.CancellationToken);

        // Act
        var replace = () => EncryptedFileReplacement.Replace(file, Encoding.UTF8.GetBytes("old"), "new", TimeSpan.FromSeconds(5), () => File.WriteAllText(file, "theirs"), TestContext.Current.CancellationToken);

        // Assert
        await replace.ShouldThrow<InvalidOperationException>();
        var content = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);
        content.ShouldBe("theirs");
        Directory.EnumerateFiles(directory.Path).ShouldHaveSingleItem();
    }
}
