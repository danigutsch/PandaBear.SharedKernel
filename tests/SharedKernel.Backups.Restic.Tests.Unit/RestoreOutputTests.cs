using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests where a restore proof puts the restored files and when it keeps them.</summary>
[Trait(TestTraitNames.CapabilityName, "RestoreProof")]
[SupportedOSPlatform("linux")]
public sealed class RestoreOutputTests : IDisposable
{
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly BackupScenario _scenario = new();
    private readonly TemporaryDirectory _outside = new();

    private string Outside => FilePaths.ResolveLinks(_outside.Path);

    [LinuxTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_files_stay_in_a_new_or_empty_target(bool exists)
    {
        // Arrange
        var target = Path.Join(Outside, "restored");
        if (exists)
        {
            Directory.CreateDirectory(target, Private);
        }

        _scenario.RestoreTo(target);

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings.Select(static finding => finding.Verdict).ShouldBe([BackupVerdict.Passed, BackupVerdict.Passed]);
        _scenario.Destinations.ShouldBe([target]);
        _scenario.Kept.ShouldBe([target]);
        Path.Join(target, "notes/kept.txt").ShouldExistAsFile();
        File.GetUnixFileMode(target).ShouldBe(Private);
    }

    [LinuxTheory]
    [InlineData("restored")]
    [InlineData("/")]
    [InlineData("")]
    [InlineData("/tmp/../tmp/restored")]
    [InlineData("/tmp/restored\n")]
    public async Task A_target_that_is_no_plain_absolute_path_is_refused(string target)
    {
        // Arrange
        _scenario.RestoreTo(target);

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[^1].Verdict.ShouldBe(BackupVerdict.Refused);
        _scenario.Destinations.ShouldBeEmpty();
        _scenario.Kept.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("with a file")]
    [InlineData("open to others")]
    [InlineData("a file")]
    [InlineData("a link")]
    [InlineData("below a missing directory")]
    [InlineData("below a directory that others can change")]
    public async Task An_unsuitable_target_is_refused(string kind)
    {
        // Arrange
        var target = Path.Join(Outside, "restored");
        switch (kind)
        {
            case "with a file":
                Directory.CreateDirectory(target, Private);
                await File.WriteAllTextAsync(Path.Join(target, "file"), "text", TestContext.Current.CancellationToken);
                break;
            case "open to others":
                Directory.CreateDirectory(target, Private | UnixFileMode.OtherRead);
                break;
            case "a file":
                await File.WriteAllTextAsync(target, "text", TestContext.Current.CancellationToken);
                break;
            case "a link":
                Directory.CreateDirectory(Path.Join(Outside, "other"), Private);
                File.CreateSymbolicLink(target, Path.Join(Outside, "other"));
                break;
            case "below a missing directory":
                target = Path.Join(Outside, "missing/restored");
                break;
            default:
                File.SetUnixFileMode(Outside, Private | UnixFileMode.OtherWrite);
                break;
        }

        _scenario.RestoreTo(target);

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[^1].Verdict.ShouldBe(BackupVerdict.Refused);
        _scenario.Destinations.ShouldBeEmpty();
        _scenario.Kept.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("home", false)]
    [InlineData("home", true)]
    [InlineData("repository", false)]
    [InlineData("repository", true)]
    public async Task A_target_below_the_home_directory_or_the_repository_is_refused(string directory, bool throughLink)
    {
        // Arrange
        var parent = directory == "home" ? _scenario.Home : _scenario.Root;
        if (throughLink)
        {
            File.CreateSymbolicLink(Path.Join(Outside, "link"), parent);
        }

        _scenario.RestoreTo(Path.Join(throughLink ? Path.Join(Outside, "link") : parent, "restored"));

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[^1].Verdict.ShouldBe(BackupVerdict.Refused);
        _scenario.Destinations.ShouldBeEmpty();
        _scenario.Kept.ShouldBeEmpty();
        Path.Exists(Path.Join(parent, "restored")).ShouldBeFalse();
    }

    [LinuxTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_target_below_the_root_of_the_source_is_refused(bool throughLink)
    {
        // Arrange
        var data = Directory.CreateDirectory(Path.Join(Outside, "data"), Private).FullName;
        var link = Path.Join(Outside, "link");
        File.CreateSymbolicLink(link, data);
        _scenario.SourceRoot = throughLink ? link : data;
        _scenario.Snapshots = BackupScenario.Snapshot(BackupScenario.Now, _scenario.SourceRoot);
        _scenario.RestoreTo(Path.Join(data, "restored"));

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[^1].ShouldBe(new BackupFinding("home", BackupVerdict.Refused, "The target is the root of a backup or below it."));
        _scenario.Destinations.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData(false, BackupVerdict.Passed)]
    [InlineData(true, BackupVerdict.Refused)]
    public async Task Only_kept_temporary_files_must_be_outside_the_root_of_the_source(bool keeps, BackupVerdict verdict)
    {
        // Arrange
        _scenario.SourceRoot = _scenario.Temporary;
        _scenario.Snapshots = BackupScenario.Snapshot(BackupScenario.Now, _scenario.SourceRoot);
        _scenario.KeepFiles(keeps);

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[^1].Verdict.ShouldBe(verdict);
        _scenario.Kept.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_target_that_is_the_missing_root_of_the_source_is_refused_before_it_is_created(bool throughLink)
    {
        // Arrange
        var missing = Path.Join(Outside, "missing");
        var link = Path.Join(Outside, "link");
        File.CreateSymbolicLink(link, missing);
        _scenario.SourceRoot = throughLink ? link : missing;
        _scenario.Snapshots = BackupScenario.Snapshot(BackupScenario.Now, _scenario.SourceRoot);
        _scenario.RestoreTo(missing);

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[^1].ShouldBe(new BackupFinding("home", BackupVerdict.Refused, "The target is the root of a backup or below it."));
        Path.Exists(missing).ShouldBeFalse();
    }

    [LinuxTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Files_are_not_kept_below_the_root_of_another_source(bool provesMachine, bool keepsTemporaryFiles)
    {
        // Arrange
        var other = keepsTemporaryFiles ? _scenario.Temporary : Directory.CreateDirectory(Path.Join(Outside, "data"), Private).FullName;
        _scenario.MoreSources = $$""", { "name": "data", "environmentFile": "~/data.env", "root": "{{other}}" }""";
        if (keepsTemporaryFiles)
        {
            _scenario.KeepFiles(true);
        }
        else
        {
            _scenario.RestoreTo(Path.Join(other, "restored"));
        }

        // Act
        var findings = provesMachine ? await _scenario.ProveMachine() : await _scenario.ProveSource();

        // Assert
        findings[^1].Verdict.ShouldBe(BackupVerdict.Refused);
        findings[^1].Message.ShouldContain("is the root of a backup or below it.", StringComparison.Ordinal);
        _scenario.Destinations.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("/")]
    [InlineData("/missing/example")]
    public async Task A_root_that_leads_to_everything_or_nowhere_is_not_compared(string leadsTo)
    {
        // Arrange
        var root = Path.Join(Outside, "root");
        File.CreateSymbolicLink(root, leadsTo);
        _scenario.SourceRoot = root;
        _scenario.Snapshots = BackupScenario.Snapshot(BackupScenario.Now, root);
        _scenario.RestoreTo(Path.Join(Outside, "restored"));

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[^1].Verdict.ShouldBe(BackupVerdict.Passed, findings[^1].Message);
    }

    [LinuxFact]
    public async Task The_root_of_a_machine_of_the_fleet_is_not_a_directory_of_this_machine()
    {
        // Arrange
        _scenario.DeclaredMachineRoot = Outside;
        _scenario.MachineSnapshots = BackupScenario.Snapshot(BackupScenario.Now, Outside);
        _scenario.RestoreTo(Path.Join(Outside, "restored"));

        // Act
        var findings = await _scenario.ProveMachine();

        // Assert
        findings[^1].Verdict.ShouldBe(BackupVerdict.Passed, findings[^1].Message);
    }

    [LinuxFact]
    public void The_temporary_directory_is_created_below_the_directory_that_was_checked()
    {
        // Arrange
        var link = Path.Join(Outside, "link");
        File.CreateSymbolicLink(link, _scenario.Temporary);

        // Act
        using var destination = RestoreDestination.Create(new RestoreOutput(), link, _scenario.Home, _scenario.Root);

        // Assert
        Path.GetDirectoryName(destination.Path).ShouldBe(_scenario.Temporary);
    }

    [LinuxFact]
    public void The_home_directory_itself_is_no_target()
    {
        // Arrange
        var home = Directory.CreateDirectory(Path.Join(Outside, "home"), Private).FullName;

        // Act
        var create = () => RestoreDestination.Create(new RestoreOutput { Target = home }, _scenario.Temporary, home, _scenario.Root);

        // Assert
        create.ShouldThrow<InvalidOperationException>();
    }

    [LinuxTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Temporary_files_stay_only_when_they_are_kept(bool keeps)
    {
        // Arrange
        _scenario.KeepFiles(keeps);

        // Act
        await _scenario.ProveSource();

        // Assert
        var destination = _scenario.Destinations.ShouldHaveSingleItem();
        Path.GetDirectoryName(destination).ShouldBe(_scenario.Temporary);
        Path.Exists(destination).ShouldBe(keeps);
        _scenario.Kept.ShouldBe(keeps ? [destination] : []);
    }

    [LinuxFact]
    public void Temporary_files_that_are_kept_must_be_outside_the_repository()
    {
        // Act
        var create = () => RestoreDestination.Create(new RestoreOutput { KeepsTemporaryFiles = true }, _scenario.Root, _scenario.Home, _scenario.Root);

        // Assert
        create.ShouldThrow<InvalidOperationException>();
        Directory.GetDirectories(_scenario.Root, "restore-proof-*").ShouldBeEmpty();
    }

    [LinuxFact]
    public void Temporary_files_that_are_removed_can_be_in_the_repository()
    {
        // Act
        using var destination = RestoreDestination.Create(new RestoreOutput(), _scenario.Root, _scenario.Home, _scenario.Root);

        // Assert
        Path.GetDirectoryName(destination.Path).ShouldBe(_scenario.Root);
    }

    [LinuxTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_kept_directory_stays_after_a_failure(bool throws)
    {
        // Arrange
        _scenario.KeepFiles(true);
        _scenario.RestoreExitCode = 1;
        _scenario.OnRestore = _ =>
        {
            if (throws)
            {
                throw new TimeoutException();
            }
        };

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[^1].Verdict.ShouldBe(BackupVerdict.Refused);
        _scenario.Kept.ShouldBe(_scenario.Destinations);
        _scenario.Kept[0].ShouldExistAsDirectory();
    }

    [LinuxFact]
    public async Task A_kept_directory_stays_private_when_the_restore_opens_it()
    {
        // Arrange
        var target = Path.Join(Outside, "restored");
        _scenario.RestoreTo(target);
        _scenario.OnRestore = static destination => File.SetUnixFileMode(destination, Private | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);

        // Act
        await _scenario.ProveSource();

        // Assert
        File.GetUnixFileMode(target).ShouldBe(Private);
    }

    [LinuxFact]
    public async Task A_target_and_kept_temporary_files_exclude_each_other()
    {
        // Arrange
        _scenario.Output = new RestoreOutput { Target = Path.Join(Outside, "restored"), KeepsTemporaryFiles = true };

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings.ShouldBe([new BackupFinding("home", BackupVerdict.Refused, "A target is always kept, so it cannot be combined with keeping the temporary files.")]);
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task The_files_of_a_machine_of_the_fleet_stay_in_a_target_too()
    {
        // Arrange
        var target = Path.Join(Outside, "restored");
        _scenario.RestoreTo(target);

        // Act
        var findings = await _scenario.ProveMachine();

        // Assert
        findings[^1].Verdict.ShouldBe(BackupVerdict.Passed);
        Path.Join(target, "notes/kept.txt").ShouldExistAsFile();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _outside.Dispose();
        _scenario.Dispose();
    }
}
