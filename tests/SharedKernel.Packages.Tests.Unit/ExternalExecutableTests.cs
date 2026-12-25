using System.Runtime.Versioning;
using static SharedKernel.Packages.Tests.Unit.ExternalSamples;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests how the engine plans and installs pinned executables.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class ExternalExecutableTests : IDisposable
{
    private const string Bin = ".local/bin/tool";

    private static readonly byte[] Program = "program"u8.ToArray();

    private readonly ExternalsScenario _scenario = new();

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();

    [Theory]
    [InlineData("raw")]
    [InlineData("bz2")]
    [InlineData("tar.gz")]
    [InlineData("zip")]
    public async Task Every_format_installs_the_pinned_executable(string format)
    {
        // Arrange
        ArchiveItem[] items = [new("tool-1.0/tool", "program", Executable: true), new("tool-1.0/readme.txt", "read me")];
        var (content, member) = format switch
        {
            "bz2" => (Bzip2, null),
            "tar.gz" => (TarGzip(items), "tool-1.0/tool"),
            "zip" => (Zip(items), "tool-1.0/tool"),
            _ => (Program, (string?)null),
        };
        _scenario.Decoder.Decodes(Bzip2, Program);
        _scenario.Executable(Bin, content, Program, format, member);

        // Act
        var plan = await _scenario.Plan();
        var report = await _scenario.Apply();
        var installed = await File.ReadAllBytesAsync(_scenario.Target(Bin), TestContext.Current.CancellationToken);

        // Assert
        plan.ShouldBePending(Bin);
        plan.Pending[0].Kind.ShouldBe(ExternalAssetKind.Executable);
        report.ShouldHaveInstalled(Bin);
        installed.ShouldBe(Program);
        _scenario.HomePaths.ShouldBe([".local", ".local/bin", Bin]);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_changed_or_non_executable_file_is_pending_and_repaired()
    {
        // Arrange
        const UnixFileMode Installed = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
        _scenario.Executable(Bin, Program, Program);
        await _scenario.Apply();
        var mode = File.GetUnixFileMode(_scenario.Target(Bin));

        // Act
        File.SetUnixFileMode(_scenario.Target(Bin), UnixFileMode.UserRead | UnixFileMode.UserWrite);
        var withoutPermission = await _scenario.Plan();
        var permissionRepaired = await _scenario.Apply();
        await File.WriteAllTextAsync(_scenario.Target(Bin), "changed", TestContext.Current.CancellationToken);
        var changed = await _scenario.Plan();
        var contentRepaired = await _scenario.Apply();

        // Assert
        mode.ShouldBe(Installed);
        withoutPermission.ShouldBePending(Bin);
        permissionRepaired.ShouldHaveInstalled(Bin);
        changed.ShouldBePending(Bin);
        contentRepaired.ShouldHaveInstalled(Bin);
    }

    [Theory]
    [InlineData("tar.gz", "The archive has no entry tool.")]
    [InlineData("zip", "The archive does not have exactly one entry tool.")]
    public async Task A_missing_member_is_not_installed(string format, string detail)
    {
        // Arrange
        ArchiveItem[] items = [new("other", "program")];
        _scenario.Executable(Bin, format == "zip" ? Zip(items) : TarGzip(items), Program, format, "tool");

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveFailed(detail);
        _scenario.HomePaths.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("tar.gz", "is not a single regular file")]
    [InlineData("zip", "does not have exactly one entry")]
    public async Task A_repeated_member_is_not_installed(string format, string detail)
    {
        // Arrange
        ArchiveItem[] items = [new("tool", "program"), new("tool", "program")];
        _scenario.Executable(Bin, format == "zip" ? Zip(items) : TarGzip(items), Program, format, "tool");

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveFailed(detail);
        _scenario.HomePaths.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_member_of_a_zip_archive_over_the_limit_is_refused_by_its_declared_length()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var archive = DamagedZip(new ArchiveItem("tool", "program"));
        var intact = Zip(new ArchiveItem("tool", "program"));
        Func<Task> readOverLimit = async () => await ZipMember.Read(archive, "tool", Program.Length - 1, ct);

        // Act
        var content = await ZipMember.Read(intact, "tool", Program.Length, ct);
        var exception = await readOverLimit.ShouldThrow<InvalidDataException>();

        // Assert
        content.ShouldBe(Program);
        exception.Message.ShouldBe("Archive entry tool is larger than 6 bytes.");
    }

    [Theory]
    [InlineData("tar.gz")]
    [InlineData("zip")]
    public async Task A_member_over_the_limit_is_not_installed(string format)
    {
        // Arrange
        var tool = new ArchiveItem("tool", "program");
        _scenario.Limits = ExternalLimits.Default with { ExecutableBytes = Program.Length - 1 };
        var content = format == "zip" ? Zip(tool) : TarGzip(tool);
        _scenario.Executable(Bin, content, Program, format, "tool");

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveFailed("Archive entry tool is larger than 6 bytes.");
        _scenario.HomePaths.ShouldBeEmpty();
    }

    [Fact]
    public async Task Content_that_differs_from_the_installed_pin_is_not_installed()
    {
        // Arrange
        _scenario.Executable(Bin, Program, "other"u8.ToArray());
        Write(_scenario.Home, new ArchiveItem(Bin, "previous"));

        // Act
        var report = await _scenario.Apply();
        var kept = await File.ReadAllTextAsync(_scenario.Target(Bin), TestContext.Current.CancellationToken);

        // Assert
        report.ShouldHaveFailed("does not match its pinned SHA-256");
        kept.ShouldBe("previous");
    }

    [Fact]
    public async Task A_missing_bzip2_fails_the_entry_without_a_download()
    {
        // Arrange
        _scenario.Executable(Bin, Bzip2, Program, "bz2");
        _scenario.Programs.Set("bzip2", null);

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveFailed("bzip2 was not found on PATH");
        _scenario.Downloads.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_decompressed_executable_over_the_limit_is_not_installed()
    {
        // Arrange
        _scenario.Limits = ExternalLimits.Default with { ExecutableBytes = Program.Length - 1 };
        _scenario.Decoder.Decodes(Bzip2, Program);
        _scenario.Executable(Bin, Bzip2, Program, "bz2");

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveFailed("bzip2 did not decompress the asset: The process wrote more output than the limit allows.");
        _scenario.HomePaths.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("tar.gz")]
    [InlineData("zip")]
    public async Task A_member_is_compared_as_written(string format)
    {
        // Arrange
        ArchiveItem[] items = [new("./tool", "program"), new("tool", "other")];
        _scenario.Executable(Bin, format == "zip" ? Zip(items) : TarGzip(items), Program, format, "./tool");

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveInstalled(Bin);
    }

    [Fact]
    public async Task An_existing_file_at_the_target_is_announced_as_replaced()
    {
        // Arrange
        _scenario.Executable(Bin, Program, Program);
        var absent = await _scenario.Plan();
        Write(_scenario.Home, new ArchiveItem(Bin, "previous"));

        // Act
        var occupied = await _scenario.Plan();
        var report = await _scenario.Apply();

        // Assert
        absent.Pending.ShouldHaveSingleItem().Replaces.ShouldBeFalse();
        occupied.Pending.ShouldHaveSingleItem().Replaces.ShouldBeTrue();
        report.ShouldHaveInstalled(Bin);
        report.Outcomes[0].Asset.Replaces.ShouldBeTrue();
    }

    [SymbolicLinkFact]
    public async Task A_link_at_an_executable_target_is_a_problem_and_is_not_followed()
    {
        // Arrange
        _scenario.Executable("tool", Program, Program);
        Write(_scenario.Home, new ArchiveItem("elsewhere", "program", Executable: true));
        File.CreateSymbolicLink(_scenario.Target("tool"), "elsewhere");

        // Act
        var plan = await _scenario.Plan();
        var report = await _scenario.Apply();

        // Assert
        plan.Pending.ShouldHaveSingleItem().Problem.ShouldBe("Symbolic links are not followed in repository paths.");
        report.ShouldHaveFailed("Symbolic links are not followed");
        new FileInfo(_scenario.Target("tool")).LinkTarget.ShouldBe("elsewhere");
        _scenario.Downloads.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_directory_at_an_executable_target_is_a_problem_and_stays()
    {
        // Arrange
        _scenario.Executable(Bin, Program, Program);
        Write(_scenario.Target(Bin), new ArchiveItem("kept", "kept"));

        // Act
        var plan = await _scenario.Plan();
        var report = await _scenario.Apply();

        // Assert
        plan.Pending.ShouldHaveSingleItem().Problem.ShouldBe("The target is a directory; an executable needs a file.");
        report.ShouldHaveFailed("The target is a directory");
        _scenario.HomePaths.ShouldContain(Bin + "/kept");
        _scenario.Downloads.Requests.ShouldBeEmpty();
    }
}
