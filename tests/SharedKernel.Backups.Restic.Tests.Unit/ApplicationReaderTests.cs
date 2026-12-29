using System.Runtime.Versioning;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests the proof that an application reads a copy of a restored file.</summary>
[Trait(TestTraitNames.CapabilityName, "RestoreProof")]
[SupportedOSPlatform("linux")]
public sealed class ApplicationReaderTests : IDisposable
{
    private const string Settings = "apps/org.example.App";

    private readonly BackupScenario _scenario = new();

    [LinuxTheory]
    [InlineData("nuget-sources", "warn : text\nE https://packages.example.invalid/v3/index.json\n", true)]
    [InlineData("nuget-sources", "D https://packages.example.invalid/v3/index.json\n", true)]
    [InlineData("nuget-sources", "EO https://packages.example.invalid/v3/index.json\n", true)]
    [InlineData("nuget-sources", "", false)]
    [InlineData("nuget-sources", "E \n", false)]
    [InlineData("nuget-sources", "Error text\n", false)]
    [InlineData("zoxide", "/home/example/notes\n", true)]
    [InlineData("zoxide", "notes\n", false)]
    [InlineData("zoxide", "", false)]
    [InlineData("flatpak-override", "[Context]\nfilesystems=home;\n", true)]
    [InlineData("flatpak-override", "[Context]\nfilesystems=\n", false)]
    [InlineData("flatpak-override", "[Context]\nunknown=home\n", false)]
    [InlineData("flatpak-override", "[Environment]\nNAME=\n", true)]
    [InlineData("flatpak-override", "[Environment]\n1NAME=a\n", false)]
    [InlineData("flatpak-override", "[Session Bus Policy]\norg.example.Bus=talk\n", true)]
    [InlineData("flatpak-override", "[System Bus Policy]\norg.example.Bus=all\n", false)]
    [InlineData("flatpak-override", "[Unknown]\nfilesystems=home\n", false)]
    public async Task The_output_of_the_application_must_show_a_setting(string reader, string output, bool isRead)
    {
        // Arrange
        _scenario.DeclareReader(Settings, reader);
        _scenario.OnRead = _ => new ProcessOutput(0, output);

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].ShouldBe(isRead
            ? new BackupFinding(Settings, BackupVerdict.Passed, $"The {reader} reader reads the restored file.")
            : new BackupFinding(Settings, BackupVerdict.Failed, $"The {reader} reader finds no setting in the restored file."));
    }

    [LinuxTheory]
    [InlineData("nuget-sources", "dotnet", "NuGet.Config")]
    [InlineData("zoxide", "zoxide", "db.zo")]
    [InlineData("flatpak-override", "flatpak", ".local/share/flatpak/overrides/org.example.App")]
    public async Task The_application_reads_a_copy_in_a_private_home_with_a_cleared_environment(string reader, string program, string copy)
    {
        // Arrange
        _scenario.DeclareReader(Settings, reader);
        var content = string.Empty;
        UnixFileMode? mode = null;
        _scenario.OnRead = run =>
        {
            content = File.ReadAllText(Path.Join(run.StartInfo.WorkingDirectory, copy));
            mode = File.GetUnixFileMode(run.StartInfo.WorkingDirectory);
            return new ProcessOutput(0, string.Empty);
        };

        // Act
        await _scenario.ProveSource();

        // Assert
        var run = _scenario.ReaderRuns.ShouldHaveSingleItem();
        run.FileName.ShouldBe("/readers/" + program);
        content.ShouldBe("the settings");
        mode.ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        run.StartInfo.WorkingDirectory.ShouldNotBe(_scenario.Destinations[0]);
        Path.Exists(run.StartInfo.WorkingDirectory).ShouldBeFalse();
        run.StartInfo.Environment["HOME"].ShouldBe(run.StartInfo.WorkingDirectory);
        run.StartInfo.Environment["PATH"].ShouldBe("/usr/bin:/bin");
        run.StartInfo.Environment.Keys.Any(static name => name.StartsWith("RESTIC", StringComparison.Ordinal) || name == "USER").ShouldBeFalse();
    }

    [LinuxFact]
    public async Task The_dotnet_reader_does_not_use_a_global_file_of_a_directory_above()
    {
        // Arrange
        _scenario.DeclareReader(Settings, "nuget-sources");
        var file = string.Empty;
        _scenario.OnRead = run =>
        {
            file = File.ReadAllText(Path.Join(run.StartInfo.WorkingDirectory, "global.json"));
            return new ProcessOutput(0, string.Empty);
        };

        // Act
        await _scenario.ProveSource();

        // Assert
        file.ShouldBe("{}");
    }

    [LinuxFact]
    public async Task An_application_that_does_not_read_the_file_fails_without_its_output()
    {
        // Arrange
        _scenario.DeclareReader(Settings, "zoxide");
        _scenario.OnRead = static _ => new ProcessOutput(1, "/secret-text", "secret-text");

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].ShouldBe(new BackupFinding(Settings, BackupVerdict.Failed, "The zoxide reader does not read the restored file."));
    }

    [LinuxFact]
    public async Task A_missing_application_is_refused()
    {
        // Arrange
        _scenario.DeclareReader(Settings, "zoxide");
        _scenario.ReaderPrograms.Set("zoxide", null);

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].ShouldBe(new BackupFinding(Settings, BackupVerdict.Refused, "The zoxide reader has no trusted zoxide program on this machine."));
    }

    [LinuxTheory]
    [InlineData(typeof(TimeoutException))]
    [InlineData(typeof(OperationCanceledException))]
    [InlineData(typeof(ProcessStartException))]
    public async Task An_application_that_does_not_answer_is_refused(Type failure)
    {
        // Arrange
        _scenario.DeclareReader(Settings, "zoxide");
        _scenario.OnRead = _ => throw (Exception)Activator.CreateInstance(failure, "secret-text")!;

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].ShouldBe(new BackupFinding(
            Settings, BackupVerdict.Refused, "The zoxide reader did not start, did not end in time, or wrote too much."));
        Path.Exists(_scenario.ReaderRuns[0].StartInfo.WorkingDirectory).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task A_proof_that_is_canceled_during_a_reader_is_canceled()
    {
        // Arrange
        _scenario.DeclareReader(Settings, "zoxide");
        using CancellationTokenSource cancellation = new();
        _scenario.OnRead = _ =>
        {
            cancellation.Cancel();
            throw new OperationCanceledException();
        };
        var verifier = await _scenario.Verifier();

        // Act
        var prove = async () => await verifier.ProveSource("home", null, cancellation.Token);

        // Assert
        await prove.ShouldThrow<OperationCanceledException>();
        Path.Exists(_scenario.Destinations[0]).ShouldBeFalse();
    }

    [LinuxFact]
    public void Programs_are_found_only_where_no_other_account_can_replace_them()
    {
        // Arrange
        _scenario.WriteHome("safe/zoxide", "program");
        _scenario.WriteHome("shared/zoxide", "program");
        _scenario.WriteHome("plain/zoxide", "program");
        const UnixFileMode Program = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        File.SetUnixFileMode(Path.Join(_scenario.Home, "safe/zoxide"), Program);
        File.SetUnixFileMode(Path.Join(_scenario.Home, "shared/zoxide"), Program);
        File.SetUnixFileMode(Path.Join(_scenario.Home, "plain/zoxide"), UnixFileMode.UserRead);
        File.SetUnixFileMode(Path.Join(_scenario.Home, "shared"), Program | UnixFileMode.OtherWrite);

        string[] directories = ["missing", "shared", "plain", "safe", "missing"];

        // Act
        var program = TrustedPrograms.Find(directories.Select(directory => Path.Join(_scenario.Home, directory, "zoxide")));

        // Assert
        program.ShouldBe(Path.Join(_scenario.Home, "safe/zoxide"));
    }

    [LinuxFact]
    public void A_program_that_others_can_write_is_not_used()
    {
        // Arrange
        _scenario.WriteHome("safe/zoxide", "program");
        File.SetUnixFileMode(Path.Join(_scenario.Home, "safe/zoxide"), UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.GroupWrite);

        // Act
        var program = TrustedPrograms.Find([Path.Join(_scenario.Home, "safe/zoxide")]);

        // Assert
        program.ShouldBeNull();
    }

    [LinuxTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_dotnet_host_is_used_only_with_the_programs_for_developers(bool hasSdk)
    {
        // Arrange
        _scenario.WriteHome("host/dotnet", "program");
        File.SetUnixFileMode(Path.Join(_scenario.Home, "host/dotnet"), UnixFileMode.UserRead | UnixFileMode.UserExecute);
        if (hasSdk)
        {
            Directory.CreateDirectory(Path.Join(_scenario.Home, "host/sdk"));
        }

        // Act
        var program = TrustedPrograms.FindDotnet([Path.Join(_scenario.Home, "host/dotnet")]);

        // Assert
        program.ShouldBe(hasSdk ? Path.Join(_scenario.Home, "host/dotnet") : null);
    }

    [LinuxFact]
    public void A_link_to_a_program_is_resolved()
    {
        // Arrange
        _scenario.WriteHome("safe/program", "program");
        File.SetUnixFileMode(Path.Join(_scenario.Home, "safe/program"), UnixFileMode.UserRead | UnixFileMode.UserExecute);
        File.CreateSymbolicLink(Path.Join(_scenario.Home, "zoxide"), Path.Join(_scenario.Home, "safe/program"));

        // Act
        var program = TrustedPrograms.Find([Path.Join(_scenario.Home, "zoxide")]);

        // Assert
        program.ShouldBe(Path.Join(_scenario.Home, "safe/program"));
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
