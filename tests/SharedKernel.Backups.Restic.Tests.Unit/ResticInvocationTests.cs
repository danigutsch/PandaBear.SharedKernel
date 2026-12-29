using System.Runtime.Versioning;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests how restic is started and which credentials it gets.</summary>
[Trait(TestTraitNames.CapabilityName, "ResticInvocation")]
[SupportedOSPlatform("linux")]
public sealed class ResticInvocationTests : IDisposable
{
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private readonly BackupScenario _scenario = new();

    [LinuxFact]
    public async Task Restic_runs_from_a_verified_copy_that_is_removed()
    {
        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Passed, finding.Message);
        var run = _scenario.ResticRuns.ShouldHaveSingleItem();
        Path.IsPathFullyQualified(run.FileName).ShouldBeTrue();
        run.FileName.ShouldNotBe(Path.Join(_scenario.Home, "bin/restic"));
        _scenario.Programs.ShouldBe([(UnixFileMode.UserRead | UnixFileMode.UserExecute, "the content of the pinned program")]);
        Path.Exists(Path.GetDirectoryName(run.FileName)).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task Restic_gets_only_the_declared_variables_and_no_secret_argument()
    {
        // Act
        await _scenario.CheckSource();

        // Assert
        var run = _scenario.ResticRuns.ShouldHaveSingleItem();
        run.Arguments.ShouldBe(["--no-cache", "--no-lock", "snapshots", "--json"]);
        run.StartInfo.Environment.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => $"{pair.Key}={pair.Value}").ShouldBe(
        [
            "HOME=" + _scenario.Home,
            "PATH=/usr/bin:/bin",
            "RESTIC_PASSWORD=" + BackupScenario.RepositoryPassword,
            "RESTIC_REPOSITORY=rest:" + BackupScenario.Endpoint,
            "RESTIC_REST_PASSWORD=" + BackupScenario.AccountPassword,
            "RESTIC_REST_USERNAME=laptop",
        ]);
    }

    [LinuxFact]
    public async Task A_program_with_another_digest_does_not_run()
    {
        // Arrange
        _scenario.Digest = new string('0', 64);

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Refused);
        finding.Message.ShouldContain("declared SHA-256", StringComparison.Ordinal);
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_program_that_is_not_executable_does_not_run()
    {
        // Arrange
        File.SetUnixFileMode(Path.Join(_scenario.Home, "bin/restic"), Private);

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Refused);
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_missing_program_is_refused()
    {
        // Arrange
        File.Delete(Path.Join(_scenario.Home, "bin/restic"));

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Refused);
    }

    [LinuxFact]
    public async Task The_certificate_authorities_are_read_through_a_private_copy()
    {
        // Arrange
        _scenario.WriteHome("real.pem", "authority");
        File.CreateSymbolicLink(Path.Join(_scenario.Home, "ca.pem"), "real.pem");
        _scenario.CertificateAuthority = "~/ca.pem";

        // Act
        await _scenario.CheckSource();

        // Assert
        _scenario.Certificates.ShouldBe(["authority"]);
        var file = _scenario.ResticRuns[0].StartInfo.Environment["RESTIC_CACERT"].ShouldNotBeNull();
        file.StartsWith(_scenario.Home, StringComparison.Ordinal).ShouldBeFalse();
        File.Exists(file).ShouldBeFalse();
    }

    [LinuxFact]
    public async Task Empty_certificate_authorities_are_refused()
    {
        // Arrange
        _scenario.WriteHome("ca.pem", string.Empty);
        _scenario.CertificateAuthority = "~/ca.pem";

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Refused);
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData(Private | UnixFileMode.GroupRead)]
    [InlineData(Private | UnixFileMode.OtherRead)]
    [InlineData(Private | UnixFileMode.UserExecute)]
    [InlineData(UnixFileMode.UserRead)]
    public async Task A_credential_file_with_another_mode_is_refused(UnixFileMode mode)
    {
        // Arrange
        File.SetUnixFileMode(Path.Join(_scenario.Home, "restic.env"), mode);

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Refused);
        finding.Message.ShouldContain("0600", StringComparison.Ordinal);
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_link_to_a_credential_file_is_refused()
    {
        // Arrange
        File.Move(Path.Join(_scenario.Home, "restic.env"), Path.Join(_scenario.Home, "other.env"));
        File.CreateSymbolicLink(Path.Join(_scenario.Home, "restic.env"), "other.env");

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Refused);
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("RESTIC_REPOSITORY=rest:https://backup.example.invalid/a")]
    [InlineData("RESTIC_PASSWORD=secret-text")]
    [InlineData("RESTIC_REPOSITORY=rest:https://backup.example.invalid/a\nRESTIC_PASSWORD=")]
    [InlineData("RESTIC_REPOSITORY=rest:https://backup.example.invalid/a\nRESTIC_PASSWORD=secret-text\nRESTIC_PASSWORD=secret-text")]
    [InlineData("RESTIC_REPOSITORY=rest:https://backup.example.invalid/a\nRESTIC_PASSWORD=secret-text\nRESTIC_PASSWORD_COMMAND=secret-text")]
    [InlineData("RESTIC_REPOSITORY=rest:https://backup.example.invalid/a\nRESTIC_PASSWORD=secret-text\nsecret-text")]
    [InlineData("RESTIC_REPOSITORY=rest:https://backup.example.invalid/a\nRESTIC_PASSWORD=secret-text\u0001")]
    [InlineData("RESTIC_REPOSITORY=rest:http://backup.example.invalid/a\nRESTIC_PASSWORD=secret-text")]
    [InlineData("RESTIC_REPOSITORY=rest:https://user:secret-text@backup.example.invalid/a\nRESTIC_PASSWORD=secret-text")]
    [InlineData("RESTIC_REPOSITORY=rest:https://backup.example.invalid/a/../b\nRESTIC_PASSWORD=secret-text")]
    [InlineData("RESTIC_REPOSITORY=rest:https://backup.example.invalid/a?b\nRESTIC_PASSWORD=secret-text")]
    [InlineData("RESTIC_REPOSITORY=/srv/secret-text\nRESTIC_PASSWORD=secret-text")]
    public async Task Invalid_credentials_are_refused_without_repeating_them(string content)
    {
        // Arrange
        _scenario.WriteEnvironment(content);

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Refused);
        finding.Message.Contains("secret-text", StringComparison.Ordinal).ShouldBeFalse(finding.Message);
        _scenario.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task Credentials_larger_than_the_limit_are_refused()
    {
        // Arrange
        _scenario.WriteEnvironment("#" + new string('x', 20000));

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Refused);
    }

    [LinuxFact]
    public async Task Credentials_that_are_not_text_are_refused()
    {
        // Arrange
        await File.WriteAllBytesAsync(Path.Join(_scenario.Home, "restic.env"), [0xff, 0xfe, 0x00], TestContext.Current.CancellationToken);

        // Act
        var finding = await _scenario.CheckSource();

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Refused);
        finding.Message.ShouldContain("not UTF-8", StringComparison.Ordinal);
    }

    [LinuxFact]
    public void Credentials_do_not_print_their_passwords()
    {
        // Arrange
        RepositoryCredentials credentials = new(new Uri(BackupScenario.Endpoint), BackupScenario.RepositoryPassword, "laptop", BackupScenario.AccountPassword);

        // Act
        var text = credentials.ToString();

        // Assert
        text.ShouldBe(nameof(RepositoryCredentials));
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
