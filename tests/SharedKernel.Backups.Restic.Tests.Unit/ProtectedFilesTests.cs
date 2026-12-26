using System.Security.Cryptography;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests which installed files are trusted.</summary>
[Trait(TestTraitNames.CapabilityName, "WindowsBackupTask")]
public sealed class ProtectedFilesTests
{
    private static readonly byte[] Content = [1, 2, 3];
    private static readonly ApprovedFile File = ApprovedFile.In(FakeWindowsFileSystem.Directory, "restic", Convert.ToHexString(SHA256.HashData(Content)), ".exe");
    private static readonly AccessList Open = new(WindowsTaskScenario.Sid, false, [new AccessRule("S-1-1-0", 0x001f01ff, true)]);

    private readonly FakeWindowsFileSystem _system = new();
    private readonly ProtectedFiles _files;

    /// <summary>Creates the files over an empty drive.</summary>
    public ProtectedFilesTests() => _files = new ProtectedFiles(_system, WindowsTaskScenario.Sid);

    [Fact]
    public async Task A_published_file_is_installed_and_can_be_held()
    {
        // Arrange
        var before = await _files.IsInstalled(File, TestContext.Current.CancellationToken);

        // Act
        _files.Publish(File, Content);

        // Assert
        var after = await _files.IsInstalled(File, TestContext.Current.CancellationToken);
        await using var held = await _files.Hold(File, TestContext.Current.CancellationToken);
        before.ShouldBeFalse();
        after.ShouldBeTrue();
        held.Position.ShouldBe(0);
    }

    [Fact]
    public async Task A_file_that_is_missing_in_an_existing_directory_is_not_installed()
    {
        // Arrange
        _system.CreateDirectory(FakeWindowsFileSystem.Directory);
        Func<Task> hold = async () => await _files.Hold(File, TestContext.Current.CancellationToken);

        // Act
        var isInstalled = await _files.IsInstalled(File, TestContext.Current.CancellationToken);

        // Assert
        isInstalled.ShouldBeFalse();
        await hold.ShouldThrow<InvalidOperationException>();
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"C:\Program Files")]
    [InlineData(FakeWindowsFileSystem.Directory)]
    public async Task A_directory_that_another_account_controls_is_refused_at_every_level(string directory)
    {
        // Arrange
        _files.Publish(File, Content);
        _system.Directories[directory] = Open;
        Func<Task> hold = async () => await _files.Hold(File, TestContext.Current.CancellationToken);
        Func<Task> check = async () => await _files.IsInstalled(File, TestContext.Current.CancellationToken);
        Action publish = () => _files.Publish(File, Content);

        // Act
        var exception = await hold.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(directory, StringComparison.Ordinal);
        await check.ShouldThrow<InvalidOperationException>();
        publish.ShouldThrow<InvalidOperationException>();
    }

    [Fact]
    public async Task A_file_that_another_account_can_change_is_refused_and_closed()
    {
        // Arrange
        _files.Publish(File, Content);
        _system.Files[File.Path] = (Content, Open);
        Func<Task> hold = async () => await _files.Hold(File, TestContext.Current.CancellationToken);

        // Act
        await hold.ShouldThrow<InvalidOperationException>();

        // Assert
        _system.Opened!.CanRead.ShouldBeFalse();
    }

    [Fact]
    public async Task A_file_with_another_digest_is_not_held()
    {
        // Arrange
        _files.Publish(File, [9]);
        Func<Task> hold = async () => await _files.Hold(File, TestContext.Current.CancellationToken);

        // Act
        var isInstalled = await _files.IsInstalled(File, TestContext.Current.CancellationToken);

        // Assert
        isInstalled.ShouldBeFalse();
        await hold.ShouldThrow<InvalidOperationException>();
    }

    [Fact]
    public void Only_a_private_credential_file_is_opened()
    {
        // Arrange
        _system.Files["own"] = (Content, FakeWindowsFileSystem.Private);
        _system.Files["shared"] = (Content, FakeWindowsFileSystem.Protected);
        Action shared = () => _files.OpenPrivate("shared");
        Action missing = () => _files.OpenPrivate("missing");

        // Act
        using var stream = _files.OpenPrivate("own");

        // Assert
        stream.CanRead.ShouldBeTrue();
        shared.ShouldThrow<InvalidOperationException>();
        _system.Opened!.CanRead.ShouldBeFalse();
        missing.ShouldThrow<InvalidOperationException>();
    }

    [Theory]
    [InlineData(@"C:\Users", true)]
    [InlineData(@"Z:\Users", false)]
    public void The_file_system_decides_what_is_local(string path, bool expected)
    {
        // Act
        var isLocal = _files.IsOnLocalDrive(path);

        // Assert
        isLocal.ShouldBe(expected);
    }
}
