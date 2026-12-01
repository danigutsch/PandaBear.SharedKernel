using System.Security.Cryptography;

namespace SharedKernel.IO.Tests;

/// <summary>Tests the offline check and the verified replacement of one installed executable.</summary>
public sealed class InstalledExecutableTests : IDisposable
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private static readonly byte[] Content = [0x7F, 0x45, 0x4C, 0x46];
    private static readonly string Pin = Convert.ToHexStringLower(SHA256.HashData(Content));

    private readonly TemporaryDirectory _directory = new();

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();

    [Fact]
    public async Task Installed_content_makes_the_next_check_report_nothing_to_do()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(_directory.Path, "bin", "tool");
        var before = await InstalledExecutable.Matches(path, Pin, ct);

        // Act
        await InstalledExecutable.Replace(path, Content, Pin, OwnerOnly, ct);
        var after = await InstalledExecutable.Matches(path, Convert.ToHexString(SHA256.HashData(Content)), ct);
        var installed = await File.ReadAllBytesAsync(path, ct);

        // Assert
        before.ShouldBeFalse();
        after.ShouldBeTrue();
        installed.ShouldBe(Content);
        Directory.GetFiles(Path.Combine(_directory.Path, "bin")).ShouldBe([path]);
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(path).ShouldBe(OwnerOnly);
        }
    }

    [Fact]
    public async Task Content_that_differs_from_the_pin_is_rejected_before_the_installed_file_changes()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(_directory.Path, "tool");
        await File.WriteAllTextAsync(path, "previous", ct);
        Func<Task> replace = () => InstalledExecutable.Replace(path, new byte[] { 1, 2, 3 }, Pin, OwnerOnly, ct).AsTask();

        // Act
        var exception = await replace.ShouldThrow<InvalidDataException>();
        var kept = await File.ReadAllTextAsync(path, ct);

        // Assert
        exception.Message.ShouldContain("pinned SHA-256", StringComparison.Ordinal);
        kept.ShouldBe("previous");
        Directory.GetFiles(_directory.Path).ShouldBe([path]);
    }

    [Fact]
    public async Task Replacement_canceled_before_publication_leaves_the_previous_file_and_no_temporary_file()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(_directory.Path, "tool");
        await File.WriteAllTextAsync(path, "previous", ct);
        var canceled = new CancellationToken(canceled: true);
        Func<Task> replace = () => InstalledExecutable.Replace(path, Content, Pin, OwnerOnly, canceled).AsTask();

        // Act
        await replace.ShouldThrowAssignableTo<OperationCanceledException>();
        var kept = await File.ReadAllTextAsync(path, ct);
        var matches = await InstalledExecutable.Matches(path, Pin, ct);

        // Assert
        kept.ShouldBe("previous");
        matches.ShouldBeFalse();
        Directory.GetFiles(_directory.Path).ShouldBe([path]);
    }

    [Fact]
    public async Task Changed_bytes_are_reported_and_repaired()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(_directory.Path, "tool");
        await InstalledExecutable.Replace(path, Content, Pin, OwnerOnly, ct);
        await File.WriteAllBytesAsync(path, [9, 9, 9], ct);
        var drifted = await InstalledExecutable.Matches(path, Pin, ct);

        // Act
        await InstalledExecutable.Replace(path, Content, Pin, OwnerOnly, ct);
        var repaired = await InstalledExecutable.Matches(path, Pin, ct);

        // Assert
        drifted.ShouldBeFalse();
        repaired.ShouldBeTrue();
    }

    [Fact]
    public async Task File_that_its_owner_cannot_execute_is_reported()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(_directory.Path, "tool");
        await InstalledExecutable.Replace(path, Content, Pin, OwnerOnly, ct);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        // Act
        var matches = await InstalledExecutable.Matches(path, Pin, ct);

        // Assert
        matches.ShouldBe(OperatingSystem.IsWindows());
    }

    [Fact(SkipType = typeof(FileSystemProbes), SkipUnless = nameof(FileSystemProbes.CanCreateSymbolicLinks), Skip = "This system does not let the test create symbolic links.")]
    public async Task Link_at_the_destination_is_reported_and_replaced_without_touching_its_target()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var elsewhere = Path.Combine(_directory.Path, "elsewhere");
        await File.WriteAllTextAsync(elsewhere, "other owner", ct);
        var path = Path.Combine(_directory.Path, "tool");
        File.CreateSymbolicLink(path, elsewhere);
        var linked = await InstalledExecutable.Matches(path, Pin, ct);

        // Act
        await InstalledExecutable.Replace(path, Content, Pin, OwnerOnly, ct);
        var replaced = await InstalledExecutable.Matches(path, Pin, ct);
        var target = await File.ReadAllTextAsync(elsewhere, ct);

        // Assert
        linked.ShouldBeFalse();
        replaced.ShouldBeTrue();
        new FileInfo(path).LinkTarget.ShouldBeNull();
        target.ShouldBe("other owner");
    }

    [Fact]
    public async Task Arguments_are_validated()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var path = Path.Combine(_directory.Path, "tool");
        Func<Task> shortPin = () => InstalledExecutable.Matches(path, "abc", ct);
        Func<Task> notHex = () => InstalledExecutable.Matches(path, new string('g', 64), ct);
        Func<Task> withoutPath = () => InstalledExecutable.Matches("", Pin, ct);
        Func<Task> notExecutable = () => InstalledExecutable.Replace(path, Content, Pin, UnixFileMode.UserRead | UnixFileMode.UserWrite, ct).AsTask();
        Func<Task> replaceWithoutPath = () => InstalledExecutable.Replace("", Content, Pin, OwnerOnly, ct).AsTask();
        Func<Task> replaceWithShortPin = () => InstalledExecutable.Replace(path, Content, "abc", OwnerOnly, ct).AsTask();

        // Act
        var shortPinError = await shortPin.ShouldThrow<ArgumentException>();
        var notHexError = await notHex.ShouldThrow<ArgumentException>();
        var modeError = await notExecutable.ShouldThrow<ArgumentException>();
        var replacePinError = await replaceWithShortPin.ShouldThrow<ArgumentException>();
        await withoutPath.ShouldThrow<ArgumentException>();
        await replaceWithoutPath.ShouldThrow<ArgumentException>();

        // Assert
        shortPinError.ParamName.ShouldBe("sha256");
        notHexError.ParamName.ShouldBe("sha256");
        modeError.ParamName.ShouldBe("mode");
        replacePinError.ParamName.ShouldBe("sha256");
        File.Exists(path).ShouldBeFalse();
    }
}
