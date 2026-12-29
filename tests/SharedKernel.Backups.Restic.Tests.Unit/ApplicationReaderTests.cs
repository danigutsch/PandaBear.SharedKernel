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
    [InlineData(
        "nuget-sources",
        "dotnet",
        "settings/NuGet.Config",
        "nuget list source --configfile HOME/settings/NuGet.Config --format Short",
        "DOTNET_CLI_HOME=HOME DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_UI_LANGUAGE=en-US DOTNET_GENERATE_ASPNET_CERTIFICATE=false DOTNET_NOLOGO=1 DOTNET_SKIP_WORKLOAD_INTEGRITY_CHECK=true")]
    [InlineData("zoxide", "zoxide", "db.zo", "query --all --list", "_ZO_DATA_DIR=HOME")]
    [InlineData("flatpak-override", "flatpak", ".local/share/flatpak/overrides/org.example.App", "override --user --show org.example.App", "")]
    public async Task The_application_reads_a_copy_in_a_private_home_with_only_its_own_variables(
        string reader, string program, string copy, string arguments, string variables)
    {
        // Arrange
        const string Common = "DBUS_SESSION_BUS_ADDRESS=unix:path=HOME/no-session-bus DBUS_SYSTEM_BUS_ADDRESS=unix:path=HOME/no-system-bus HOME=HOME LC_ALL=C "
            + "PATH=/usr/bin:/bin TMPDIR=HOME XDG_DATA_HOME=HOME/.local/share XDG_RUNTIME_DIR=HOME ";
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(variables);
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
        var home = run.StartInfo.WorkingDirectory;
        run.FileName.ShouldBe("/readers/" + program);
        run.Arguments.Select(argument => argument.Replace(home, "HOME", StringComparison.Ordinal)).ShouldBe(arguments.Split(' '));
        run.StartInfo.Environment.Select(variable => $"{variable.Key}={variable.Value!.Replace(home, "HOME", StringComparison.Ordinal)}").Order(StringComparer.Ordinal)
            .ShouldBe((Common + variables).Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));
        content.ShouldBe("the settings");
        mode.ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        home.ShouldNotBe(_scenario.Destinations[0]);
        Path.Exists(home).ShouldBeFalse();
    }

    [LinuxTheory]
    [InlineData(59, BackupVerdict.Passed)]
    [InlineData(60, BackupVerdict.Refused)]
    public async Task An_application_has_one_minute(int seconds, BackupVerdict verdict)
    {
        // Arrange
        ManualTimeProvider clock = new(BackupScenario.Now);
        _scenario.Time = clock;
        _scenario.DeclareReader(Settings, "zoxide");
        _scenario.OnRead = _ =>
        {
            clock.Advance(TimeSpan.FromSeconds(seconds));
            _scenario.RunToken.ThrowIfCancellationRequested();
            return new ProcessOutput(0, "/home/example/notes\n");
        };

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].Verdict.ShouldBe(verdict);
    }

    [LinuxFact]
    public async Task A_copy_that_is_not_removed_is_reported_with_its_directory()
    {
        // Arrange
        _scenario.DeclareReader(Settings, "zoxide");
        _scenario.OnRead = static run =>
        {
            Directory.Move(run.StartInfo.WorkingDirectory, run.StartInfo.WorkingDirectory + ".moved");
            Directory.CreateDirectory(run.StartInfo.WorkingDirectory);
            return new ProcessOutput(0, "/home/example/notes\n");
        };

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        var home = _scenario.ReaderRuns.ShouldHaveSingleItem().StartInfo.WorkingDirectory;
        findings[1].ShouldBe(new BackupFinding(
            Settings, BackupVerdict.Refused, $"The private home {home} of the zoxide reader could not be removed. It can hold a copy of the restored file, so delete it."));
    }

    [LinuxFact]
    public async Task A_copy_that_is_not_removed_is_reported_also_after_a_cancellation()
    {
        // Arrange
        _scenario.DeclareReader(Settings, "zoxide");
        _scenario.Proofs += """, { "path": "notes/kept.txt", "content": "json" }""";
        using CancellationTokenSource cancellation = new();
        _scenario.OnRead = run =>
        {
            Directory.Move(run.StartInfo.WorkingDirectory, run.StartInfo.WorkingDirectory + ".moved");
            Directory.CreateDirectory(run.StartInfo.WorkingDirectory);
            cancellation.Cancel();
            throw new OperationCanceledException(cancellation.Token);
        };
        var verifier = await _scenario.Verifier();

        // Act
        var findings = await verifier.ProveSource("home", null, cancellation.Token);

        // Assert
        var home = _scenario.ReaderRuns.ShouldHaveSingleItem().StartInfo.WorkingDirectory;
        findings.Skip(1).ShouldBe(
        [
            new BackupFinding(
                Settings, BackupVerdict.Refused, $"The private home {home} of the zoxide reader could not be removed. It can hold a copy of the restored file, so delete it."),
            new BackupFinding("home", BackupVerdict.Refused, "The proof was canceled."),
        ]);
    }

    [LinuxFact]
    public async Task A_copy_that_is_not_removed_is_reported_also_when_a_later_proof_is_canceled()
    {
        // Arrange
        const string other = "notes/other.txt";
        _scenario.DeclareReader(Settings, "zoxide");
        _scenario.Restored[other] = "the settings";
        _scenario.Proofs += $$""", { "path": "{{other}}", "reader": "zoxide" }""";
        using CancellationTokenSource cancellation = new();
        _scenario.OnRead = run =>
        {
            if (_scenario.ReaderRuns.Count > 1)
            {
                cancellation.Cancel();
                throw new OperationCanceledException(cancellation.Token);
            }

            Directory.Move(run.StartInfo.WorkingDirectory, run.StartInfo.WorkingDirectory + ".moved");
            Directory.CreateDirectory(run.StartInfo.WorkingDirectory);
            return new ProcessOutput(0, "/home/example/notes\n");
        };
        var verifier = await _scenario.Verifier();

        // Act
        var findings = await verifier.ProveSource("home", null, cancellation.Token);

        // Assert
        var home = _scenario.ReaderRuns[0].StartInfo.WorkingDirectory;
        findings.Skip(1).ShouldBe(
        [
            new BackupFinding(
                Settings, BackupVerdict.Refused, $"The private home {home} of the zoxide reader could not be removed. It can hold a copy of the restored file, so delete it."),
            new BackupFinding("home", BackupVerdict.Refused, "The proof was canceled."),
        ]);
    }

    [LinuxTheory]
    [InlineData("zoxide", ".cargo/bin", true)]
    [InlineData("zoxide", ".local/bin", true)]
    [InlineData("zoxide", "bin", false)]
    [InlineData("flatpak", ".local/bin", false)]
    public void Only_zoxide_is_also_looked_up_in_the_home_directory(string command, string directory, bool isFound)
    {
        // Arrange
        _scenario.WriteHome($"{directory}/{command}", "program");
        File.SetUnixFileMode(Path.Join(_scenario.Home, directory, command), UnixFileMode.UserRead | UnixFileMode.UserExecute);
        TrustedPrograms programs = new(_scenario.Home, Path.Join(_scenario.Root, "system"));

        // Act
        var program = programs.Find(command);

        // Assert
        program.ShouldBe(isFound ? Path.Join(_scenario.Home, directory, command) : null);
    }

    [LinuxFact]
    public void The_program_of_the_system_comes_first()
    {
        // Arrange
        _scenario.WriteHome(".cargo/bin/zoxide", "program");
        _scenario.WriteRepository("system/zoxide", "program");
        File.SetUnixFileMode(Path.Join(_scenario.Home, ".cargo/bin/zoxide"), UnixFileMode.UserRead | UnixFileMode.UserExecute);
        File.SetUnixFileMode(Path.Join(_scenario.Root, "system/zoxide"), UnixFileMode.UserRead | UnixFileMode.UserExecute);

        // Act
        var program = new TrustedPrograms(_scenario.Home, Path.Join(_scenario.Root, "system")).Find("zoxide");

        // Assert
        program.ShouldBe(Path.Join(_scenario.Root, "system/zoxide"));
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
        File.SetUnixFileMode(Path.Join(_scenario.Home, "safe/zoxide"), UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.OtherWrite);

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
