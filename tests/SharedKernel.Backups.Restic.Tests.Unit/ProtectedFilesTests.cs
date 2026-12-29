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
        _system.CreateDirectory(FakeWindowsFileSystem.Directory, isPrivate: false);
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

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"C:\Program Files")]
    [InlineData(FakeWindowsFileSystem.Directory)]
    public async Task A_link_at_any_level_is_refused_although_its_target_is_protected(string directory)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(directory);
        _files.Publish(File, Content);
        _system.Directories[directory] = _system.Directories[directory] with { IsLink = true };
        Func<Task> hold = async () => await _files.Hold(File, TestContext.Current.CancellationToken);
        Func<Task> check = async () => await _files.IsInstalled(File, TestContext.Current.CancellationToken);
        Action publish = () => _files.Publish(File, Content);

        // Act
        var exception = await hold.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldStartWith(directory + " is a link", StringComparison.Ordinal);
        await check.ShouldThrow<InvalidOperationException>();
        publish.ShouldThrow<InvalidOperationException>();
    }

    [Fact]
    public async Task A_link_in_place_of_a_file_is_refused_and_closed()
    {
        // Arrange
        _files.Publish(File, Content);
        _system.Files[File.Path] = (Content, FakeWindowsFileSystem.Protected with { IsLink = true });
        Func<Task> hold = async () => await _files.Hold(File, TestContext.Current.CancellationToken);
        Func<Task> check = async () => await _files.IsInstalled(File, TestContext.Current.CancellationToken);

        // Act
        var exception = await hold.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("is a link", StringComparison.Ordinal);
        _system.Opened!.CanRead.ShouldBeFalse();
        await check.ShouldThrow<InvalidOperationException>();
    }

    [Fact]
    public async Task A_missing_directory_below_a_link_is_refused_and_not_created()
    {
        // Arrange
        _system.Directories[@"C:\Program Files"] = FakeWindowsFileSystem.Protected with { IsLink = true };
        Action publish = () => _files.Publish(File, Content);
        Func<Task> check = async () => await _files.IsInstalled(File, TestContext.Current.CancellationToken);

        // Act
        publish.ShouldThrow<InvalidOperationException>();

        // Assert
        await check.ShouldThrow<InvalidOperationException>();
        _system.Directories.ShouldHaveCount(2);
    }

    [Fact]
    public void A_directory_that_is_a_link_after_its_creation_gets_no_file()
    {
        // Arrange
        _system.CreatedAccess = FakeWindowsFileSystem.Protected with { IsLink = true };
        Action publish = () => _files.Publish(File, Content);

        // Act
        publish.ShouldThrow<InvalidOperationException>();

        // Assert
        _system.Files.ShouldBeEmpty();
    }

    [Fact]
    public void A_directory_above_the_protected_one_is_not_created()
    {
        // Arrange
        _system.Directories.Remove(@"C:\Program Files");
        Action publish = () => _files.Publish(File, Content);

        // Act
        var exception = publish.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("does not exist", StringComparison.Ordinal);
        _system.Directories.ShouldHaveCount(1);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("link")]
    [InlineData("open")]
    [InlineData("relative")]
    public void A_program_that_another_account_can_replace_is_refused(string state)
    {
        // Arrange
        _files.Publish(File, Content);
        _system.Files[File.Path] = (Content, state == "link" ? FakeWindowsFileSystem.Protected with { IsLink = true } : Open);
        if (state == "missing")
        {
            _system.Files.Clear();
        }

        Action check = () => _files.RequireProtected(state == "relative" ? "worker.exe" : File.Path);

        // Act
        var exception = check.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldNotBeEmpty();
    }

    [Fact]
    public void A_protected_program_is_accepted_and_closed()
    {
        // Arrange
        _files.Publish(File, Content);

        // Act
        _files.RequireProtected(File.Path);

        // Assert
        _system.Opened.ShouldNotBeNull().CanRead.ShouldBeFalse();
    }

    [Fact]
    public void A_prepared_directory_is_created_once_and_checked()
    {
        // Arrange
        const string path = FakeWindowsFileSystem.Directory + @"\temp";
        _files.Publish(File, Content);
        _files.PreparePrivateDirectory(path);
        _system.Directories[path] = Open;
        Action prepare = () => _files.PreparePrivateDirectory(path);

        // Act
        prepare.ShouldThrow<InvalidOperationException>();

        // Assert
        _system.Directories[path].ShouldBe(Open);
    }

    [Fact]
    public void A_private_directory_is_created_without_access_for_other_accounts()
    {
        // Arrange
        const string path = FakeWindowsFileSystem.Directory + @"\temp";
        _files.Publish(File, Content);

        // Act
        _files.PreparePrivateDirectory(path);

        // Assert
        _system.Directories[path].ShouldBe(FakeWindowsFileSystem.Protected);
        _system.Directories[FakeWindowsFileSystem.Directory].ShouldBe(FakeWindowsFileSystem.Readable);
    }

    [Fact]
    public void A_private_directory_that_other_accounts_can_read_is_refused()
    {
        // Arrange
        const string path = FakeWindowsFileSystem.Directory + @"\temp";
        _files.Publish(File, Content);
        _system.Directories[path] = FakeWindowsFileSystem.Readable;
        Action prepare = () => _files.PreparePrivateDirectory(path);

        // Act
        var exception = prepare.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("no other account may have access", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_protected_directory_on_a_removable_or_network_drive_is_refused()
    {
        // Arrange
        const string directory = @"Z:\Backup";
        var file = ApprovedFile.In(directory, "restic", File.Sha256, ".exe");
        _system.Directories[@"Z:\"] = FakeWindowsFileSystem.Protected;
        _system.Directories[directory] = FakeWindowsFileSystem.Protected;
        _system.Files[file.Path] = (Content, FakeWindowsFileSystem.Protected);
        Func<Task> hold = async () => await _files.Hold(file, TestContext.Current.CancellationToken);
        Func<Task> check = async () => await _files.IsInstalled(file, TestContext.Current.CancellationToken);
        Action[] others = [() => _files.Publish(file, Content), () => _files.RequireProtected(file.Path), () => _files.PreparePrivateDirectory(directory + @"\temp")];

        // Act
        var exception = await hold.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("fixed local drive", StringComparison.Ordinal);
        await check.ShouldThrow<InvalidOperationException>();
        others.ShouldAllSatisfy(static action => action.ShouldThrow<InvalidOperationException>());
    }

    [Fact]
    public void Only_a_private_credential_file_is_opened()
    {
        // Arrange
        _system.Files["own"] = (Content, FakeWindowsFileSystem.Private);
        _system.Files["linked"] = (Content, FakeWindowsFileSystem.Private with { IsLink = true });
        _system.Files["shared"] = (Content, FakeWindowsFileSystem.Protected);
        Action shared = () => _files.OpenPrivate("shared");
        Action linked = () => _files.OpenPrivate("linked");
        Action missing = () => _files.OpenPrivate("missing");

        // Act
        using var stream = _files.OpenPrivate("own");

        // Assert
        stream.CanRead.ShouldBeTrue();
        shared.ShouldThrow<InvalidOperationException>();
        _system.Opened!.CanRead.ShouldBeFalse();
        linked.ShouldThrow<InvalidOperationException>();
        missing.ShouldThrow<InvalidOperationException>();
    }

    [Theory]
    [InlineData(@"C:\Users", true)]
    [InlineData(@"Z:\Users", false)]
    public void The_file_system_decides_which_drive_is_fixed(string path, bool expected)
    {
        // Act
        var isFixed = _files.IsOnFixedDrive(path);

        // Assert
        isFixed.ShouldBe(expected);
    }

    [Fact]
    public void A_report_is_readable_only_by_the_account_of_the_task_in_a_directory_that_is_created()
    {
        // Arrange
        const string Report = FakeWindowsFileSystem.Directory + @"\last-run.json";

        // Act
        using var stream = _files.CreateReport(Report);

        // Assert
        stream.CanWrite.ShouldBeTrue();
        _system.Directories.Keys.ShouldContain(FakeWindowsFileSystem.Directory);
        _system.Readers[Report].ShouldBe(WindowsTaskScenario.Sid);
    }

    [Fact]
    public void Only_a_directory_that_no_other_account_controls_is_pruned()
    {
        // Arrange
        _system.CreateDirectory(FakeWindowsFileSystem.Directory, isPrivate: false);
        _system.Directories["open"] = Open;
        Action open = () => _files.Prune("open", "*.log", 2);

        // Act
        _files.Prune(FakeWindowsFileSystem.Directory, "*.log", 2);

        // Assert
        open.ShouldThrow<InvalidOperationException>();
        _system.Pruned.ShouldBe([(FakeWindowsFileSystem.Directory, "*.log", 2)]);
    }
}
