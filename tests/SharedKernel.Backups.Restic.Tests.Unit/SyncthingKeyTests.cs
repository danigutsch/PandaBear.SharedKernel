using System.Runtime.Versioning;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests the proof that a restored private key belongs to the restored certificate of a Syncthing device.</summary>
[Trait(TestTraitNames.CapabilityName, "RestoreProof")]
[SupportedOSPlatform("linux")]
public sealed class SyncthingKeyTests : IDisposable
{
    private const string OtherKey = "The restored private key does not belong to the restored certificate.";
    private const string NotPrivate = "The restored private key must have mode 0400 or 0600.";

    private readonly BackupScenario _scenario = new();

    [LinuxTheory]
    [InlineData(false, UnixFileMode.UserRead | UnixFileMode.UserWrite)]
    [InlineData(false, UnixFileMode.UserRead)]
    [InlineData(true, UnixFileMode.UserRead | UnixFileMode.UserWrite)]
    public async Task The_private_key_of_the_certificate_passes(bool isRsa, UnixFileMode mode)
    {
        // Arrange
        var certificate = isRsa ? TestCertificate.CreateRsa() : TestCertificate.Create();
        _scenario.RestoreDevice(certificate, certificate.Key, mode);

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].ShouldBe(new BackupFinding("sync/cert.pem", BackupVerdict.Passed, "The restored certificate and private key belong to the declared device."));
        _scenario.ResticRuns[1].Arguments.TakeLast(4).ShouldBe(["--include", "/sync/cert.pem", "--include", "/sync/key.pem"]);
    }

    [LinuxFact]
    public async Task A_key_that_has_a_proof_of_its_own_is_restored_once()
    {
        // Arrange
        var certificate = TestCertificate.Create();
        _scenario.RestoreDevice(certificate, certificate.Key);
        _scenario.Proofs += """, { "path": "sync/key.pem" }""";

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings.Select(static finding => finding.Verdict).ShouldBe([BackupVerdict.Passed, BackupVerdict.Passed, BackupVerdict.Passed]);
        _scenario.ResticRuns[1].Arguments.Count(static argument => argument == "/sync/key.pem").ShouldBe(1);
    }

    [LinuxFact]
    public async Task The_key_of_another_device_fails()
    {
        // Arrange
        _scenario.RestoreDevice(TestCertificate.Create(), TestCertificate.Create().Key);

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].ShouldBe(new BackupFinding("sync/cert.pem", BackupVerdict.Failed, OtherKey));
    }

    [LinuxFact]
    public async Task A_key_with_the_public_point_of_the_certificate_and_another_secret_fails()
    {
        // Arrange
        var certificate = TestCertificate.Create();
        _scenario.RestoreDevice(certificate, TestCertificate.WithOtherSecret(certificate.Key));

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].Verdict.ShouldBe(BackupVerdict.Failed);
    }

    [LinuxFact]
    public async Task A_file_that_is_no_key_fails_without_its_content()
    {
        // Arrange
        _scenario.RestoreDevice(TestCertificate.Create(), "secret-text");

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].ShouldBe(new BackupFinding("sync/cert.pem", BackupVerdict.Failed, OtherKey));
    }

    [LinuxFact]
    public async Task A_key_of_an_algorithm_that_cannot_be_checked_is_refused()
    {
        // Arrange
        var certificate = TestCertificate.CreateEd25519();
        _scenario.RestoreDevice(certificate, certificate.Key);

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].ShouldBe(new BackupFinding(
            "sync/cert.pem", BackupVerdict.Refused, "The certificate has a key that is neither ECDSA nor RSA, so the private key cannot be checked."));
    }

    [LinuxTheory]
    [InlineData(false, NotPrivate)]
    [InlineData(true, "The snapshot does not hold the private key.")]
    public async Task A_key_that_is_missing_or_open_fails_whatever_its_algorithm_is(bool isMissing, string message)
    {
        // Arrange
        var certificate = TestCertificate.CreateEd25519();
        _scenario.RestoreDevice(certificate, certificate.Key, UnixFileMode.UserRead | UnixFileMode.OtherRead);
        if (isMissing)
        {
            _scenario.OnRestore = static destination => File.Delete(Path.Join(destination, "sync/key.pem"));
        }

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].ShouldBe(new BackupFinding("sync/cert.pem", BackupVerdict.Failed, message));
    }

    [LinuxFact]
    public async Task The_key_of_a_certificate_of_another_device_is_not_checked()
    {
        // Arrange
        var certificate = TestCertificate.Create();
        _scenario.RestoreDevice(certificate with { Device = TestCertificate.Create().Device }, certificate.Key);

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].Message.ShouldBe("The restored file is not the certificate of the declared device.");
    }

    [LinuxTheory]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead)]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute)]
    public async Task A_key_with_another_mode_fails(UnixFileMode mode)
    {
        // Arrange
        var certificate = TestCertificate.Create();
        _scenario.RestoreDevice(certificate, certificate.Key, mode);

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].ShouldBe(new BackupFinding("sync/cert.pem", BackupVerdict.Failed, NotPrivate));
    }

    [LinuxFact]
    public async Task A_key_that_the_snapshot_lacks_fails()
    {
        // Arrange
        var certificate = TestCertificate.Create();
        _scenario.RestoreDevice(certificate, certificate.Key);
        _scenario.OnRestore = static destination => File.Delete(Path.Join(destination, "sync/key.pem"));

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].ShouldBe(new BackupFinding("sync/cert.pem", BackupVerdict.Failed, "The snapshot does not hold the private key."));
    }

    [LinuxFact]
    public async Task A_key_that_is_a_link_fails_without_being_followed()
    {
        // Arrange
        var certificate = TestCertificate.Create();
        _scenario.RestoreDevice(certificate, certificate.Key);
        _scenario.WriteHome("key.pem", certificate.Key);
        File.SetUnixFileMode(Path.Join(_scenario.Home, "key.pem"), UnixFileMode.UserRead);
        _scenario.OnRestore = destination =>
        {
            File.Delete(Path.Join(destination, "sync/key.pem"));
            File.CreateSymbolicLink(Path.Join(destination, "sync/key.pem"), Path.Join(_scenario.Home, "key.pem"));
        };

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].ShouldBe(new BackupFinding(
            "sync/cert.pem", BackupVerdict.Failed, "The restored private key is not a readable regular file that is reached without links."));
    }

    [LinuxTheory]
    [InlineData(0)]
    [InlineData((64 * 1024) + 1)]
    public async Task A_key_that_is_empty_or_too_large_fails(int length)
    {
        // Arrange
        _scenario.RestoreDevice(TestCertificate.Create(), new string('a', length));

        // Act
        var findings = await _scenario.ProveSource();

        // Assert
        findings[1].ShouldBe(new BackupFinding("sync/cert.pem", BackupVerdict.Failed, "The restored private key is empty or larger than 64 KiB."));
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
