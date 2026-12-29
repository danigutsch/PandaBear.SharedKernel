using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests and helpers of the GitHub App library.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class CredentialInspectionTests
{
    [Fact]
    public void Healthy_credentials_report_no_problem()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var files = new CredentialFiles(Path.Combine(root.Path, "c"));
        files.Install(new AppCredentials(5, 6), TestKeys.PrivatePem, overwrite: false);

        // Act
        var findings = files.Inspect();

        // Assert
        findings.ShouldNotContain(finding => finding.IsProblem);
        findings.ShouldContain(finding => finding.Message.Contains("App 5, installation 6", StringComparison.Ordinal));
        findings.ShouldContain(finding => finding.Message.Contains("RSA, 2048 bits", StringComparison.Ordinal));
        findings.ShouldNotContain(finding => finding.Message.Contains("PRIVATE", StringComparison.Ordinal));
    }

    [UnixFact]
    public void Wider_modes_are_problems()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var files = new CredentialFiles(Path.Combine(root.Path, "c"));
        files.Install(new AppCredentials(5, 6), TestKeys.PrivatePem, overwrite: false);
        File.SetUnixFileMode(files.Directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);
        File.SetUnixFileMode(files.KeyPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);
        File.SetUnixFileMode(files.SettingsPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        // Act
        var problems = files.Inspect().Where(finding => finding.IsProblem).Select(finding => finding.Message).ToArray();

        // Assert
        problems.Length.ShouldBe(3);
        problems.ShouldContain(message => message.Contains("0750 is wider than 0700", StringComparison.Ordinal));
        problems.ShouldContain(message => message.Contains("0604 is wider than 0600", StringComparison.Ordinal));
        problems.ShouldContain(message => message.Contains("0700 is wider than 0600", StringComparison.Ordinal));
    }

    [UnixFact]
    public void Narrower_modes_are_not_problems()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var files = new CredentialFiles(Path.Combine(root.Path, "c"));
        files.Install(new AppCredentials(5, 6), TestKeys.PrivatePem, overwrite: false);
        File.SetUnixFileMode(files.KeyPath, UnixFileMode.UserRead);

        // Act
        var findings = files.Inspect();

        // Assert
        findings.ShouldNotContain(finding => finding.IsProblem);
    }

    [Fact]
    public void Missing_files_are_problems()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var files = new CredentialFiles(Path.Combine(root.Path, "none"));

        // Act
        var findings = files.Inspect();

        // Assert
        findings.Count(finding => finding.IsProblem).ShouldBe(5);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"appId":"x","installationId":2}""")]
    [InlineData("""{"appId":0,"installationId":2}""")]
    [InlineData("""{"appId":1,"installationId":-2}""")]
    public void Malformed_settings_are_problems_and_cannot_be_loaded(string settings)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var files = new CredentialFiles(root.Path);
        files.Install(new AppCredentials(5, 6), TestKeys.PrivatePem, overwrite: false);
        File.WriteAllText(files.SettingsPath, settings);

        // Act
        var problem = files.Inspect().Where(finding => finding.IsProblem).ToArray().ShouldHaveSingleItem();
        Action load = () => files.Load().Dispose();
        var exception = load.ShouldThrow<GitHubAppException>();

        // Assert
        problem.Message.ShouldContain("settings", StringComparison.Ordinal);
        exception.Message.ShouldContain("positive integers", StringComparison.Ordinal);
    }

    [Fact]
    public void A_key_that_is_not_a_private_key_is_a_problem_without_its_text()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var files = new CredentialFiles(root.Path);
        files.Install(new AppCredentials(5, 6), TestKeys.PrivatePem, overwrite: false);
        File.WriteAllText(files.KeyPath, TestKeys.PublicPem);

        // Act
        var problem = files.Inspect().Where(finding => finding.IsProblem).ToArray().ShouldHaveSingleItem();

        // Assert
        problem.Message.ShouldContain("private key", StringComparison.Ordinal);
        problem.Message.ShouldNotContain("PUBLIC", StringComparison.Ordinal);
    }
}
