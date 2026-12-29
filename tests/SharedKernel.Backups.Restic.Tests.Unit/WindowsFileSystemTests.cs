using System.Diagnostics;
using System.Runtime.Versioning;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests what the file system of a real Windows host reports. No test needs elevation or leaves its temporary directory.</summary>
[SupportedOSPlatform("windows")]
[Trait(TestTraitNames.CapabilityName, "WindowsBackupTask")]
public sealed class WindowsFileSystemTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly WindowsFileSystem _system = new();

    [WindowsFact]
    public async Task A_junction_is_reported_as_a_link_and_a_directory_is_not()
    {
        // Arrange
        var target = Directory.CreateDirectory(Path.Join(_directory.Path, "target")).FullName;
        var junction = Path.Join(_directory.Path, "junction");
        ProcessStartInfo startInfo = new(Path.Join(Environment.SystemDirectory, "cmd.exe"), ["/c", "mklink", "/J", junction, target]) { UseShellExecute = false };
        var created = await new BoundedProcessRunner().Run(startInfo, null, TestContext.Current.CancellationToken);

        // Act
        var plain = _system.DirectoryAccess(target);
        var linked = _system.DirectoryAccess(junction);

        // Assert
        created.ExitCode.ShouldBe(0);
        plain.IsLink.ShouldBeFalse();
        plain.Owner.ShouldNotBeNull();
        plain.Rules.ShouldNotBeNull().ShouldNotBeEmpty();
        linked.IsLink.ShouldBeTrue();
    }

    [WindowsFact]
    public async Task An_open_file_has_its_content_and_access_rules_and_a_missing_one_is_null()
    {
        // Arrange
        var path = Path.Join(_directory.Path, "file.txt");
        await File.WriteAllTextAsync(path, "content", TestContext.Current.CancellationToken);

        // Act
        var missing = _system.Open(path + ".missing", out var none);
        await using var stream = _system.Open(path, out var access);

        // Assert
        missing.ShouldBeNull();
        none.ShouldBeNull();
        access.ShouldNotBeNull().IsLink.ShouldBeFalse();
        using StreamReader reader = new(stream.ShouldNotBeNull());
        var content = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
        content.ShouldBe("content");
    }

    [WindowsFact]
    public async Task A_file_is_not_read_as_a_directory_and_the_system_drive_is_fixed()
    {
        // Arrange
        var path = Path.Join(_directory.Path, "file.txt");
        await File.WriteAllTextAsync(path, "content", TestContext.Current.CancellationToken);
        Action read = () => _system.DirectoryAccess(path);

        // Act
        var isFixed = _system.IsOnFixedDrive(Environment.SystemDirectory);

        // Assert
        isFixed.ShouldBeTrue();
        read.ShouldThrow<InvalidOperationException>();
    }

    [WindowsFact]
    public void The_last_files_by_name_are_kept_and_others_do_not_match()
    {
        // Arrange
        string[] names = ["backup-1.log", "backup-2.log", "backup-3.log", "last-run.json"];
        foreach (var name in names)
        {
            File.WriteAllText(Path.Join(_directory.Path, name), name);
        }

        // Act
        _system.Prune(_directory.Path, "backup-*.log", 2);

        // Assert
        string?[] kept = [.. Directory.GetFiles(_directory.Path).Select(Path.GetFileName).Order(StringComparer.Ordinal)];
        kept.ShouldBe(["backup-2.log", "backup-3.log", "last-run.json"]);
    }

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
