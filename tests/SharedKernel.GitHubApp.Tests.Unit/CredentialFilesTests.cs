using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests and helpers of the GitHub App library.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class CredentialFilesTests
{
    [UnixFact]
    public void Install_creates_a_private_directory_and_private_files()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var files = new CredentialFiles(Path.Combine(root.Path, "a", "b"));

        // Act
        files.Install(new AppCredentials(12, 34), TestKeys.PrivatePem, overwrite: false);

        // Assert
        File.GetUnixFileMode(files.Directory).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.GetUnixFileMode(Path.GetDirectoryName(files.Directory)!).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.GetUnixFileMode(files.KeyPath).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.GetUnixFileMode(files.SettingsPath).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.ReadAllText(files.SettingsPath).ShouldBe("{\"appId\": 12, \"installationId\": 34}\n");
        Directory.GetFiles(files.Directory).Length.ShouldBe(2);
        using var identity = files.Load();
        identity.Credentials.ShouldBe(new AppCredentials(12, 34));
    }

    [UnixTheory]
    [InlineData(UnixFileMode.GroupRead)]
    [InlineData(UnixFileMode.OtherExecute)]
    public void Load_refuses_a_directory_that_lets_others_in(UnixFileMode extra)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var files = new CredentialFiles(Path.Combine(root.Path, "app"));
        files.Install(new AppCredentials(12, 34), TestKeys.PrivatePem, overwrite: false);
        File.SetUnixFileMode(files.Directory, File.GetUnixFileMode(files.Directory) | extra);

        // Act
        Action load = () => files.Load().Dispose();
        var exception = load.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
        exception.Message.ShouldContain("which lets group or others in", StringComparison.Ordinal);
    }

    [SymbolicLinkFact]
    public void Load_refuses_a_directory_that_is_a_symbolic_link()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var target = new CredentialFiles(Path.Combine(root.Path, "app"));
        target.Install(new AppCredentials(12, 34), TestKeys.PrivatePem, overwrite: false);
        var link = Path.Combine(root.Path, "link");
        Directory.CreateSymbolicLink(link, target.Directory);

        // Act
        Action load = () => new CredentialFiles(link).Load().Dispose();
        var exception = load.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
        exception.Message.ShouldContain("is a symbolic link", StringComparison.Ordinal);
    }

    [Fact]
    public void A_directory_whose_access_control_list_cannot_be_read_is_refused()
    {
        // Arrange
        var cause = new UnauthorizedAccessException();

        // Act
        Action check = () => CredentialFiles.IsClosed("example", _ => throw cause);
        var exception = check.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
        exception.InnerException.ShouldBe(cause);
        exception.Message.ShouldBe("The directory 'example' is refused: its access control list cannot be read.");
    }

    [Fact]
    public void Plan_describes_the_writes_without_writing()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var files = new CredentialFiles(Path.Combine(root.Path, "new"));

        // Act
        var plan = files.Plan(new AppCredentials(1, 2), TestKeys.PrivatePem, overwrite: false);

        // Assert
        plan.Count.ShouldBe(3);
        plan[0].ShouldContain("create directory", StringComparison.Ordinal);
        Directory.Exists(files.Directory).ShouldBeFalse();
    }

    [UnixFact]
    public void Existing_files_are_kept_without_overwrite_and_replaced_with_it()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var files = new CredentialFiles(root.Path);
        files.Install(new AppCredentials(1, 2), TestKeys.PrivatePem, overwrite: false);

        // Act
        Action refuse = () => files.Install(new AppCredentials(3, 4), TestKeys.PrivatePem, overwrite: false);
        var exception = refuse.ShouldThrow<GitHubAppException>();
        var kept = File.ReadAllText(files.SettingsPath);
        files.Install(new AppCredentials(3, 4), TestKeys.PrivatePem, overwrite: true);

        // Assert
        exception.Message.ShouldContain("already exists", StringComparison.Ordinal);
        kept.ShouldContain("\"appId\": 1,", StringComparison.Ordinal);
        File.ReadAllText(files.SettingsPath).ShouldContain("\"appId\": 3,", StringComparison.Ordinal);
        File.GetUnixFileMode(files.KeyPath).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(-1, 1)]
    public void IDs_that_are_not_positive_write_nothing(long appId, long installationId)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var files = new CredentialFiles(Path.Combine(root.Path, "x"));

        // Act
        Action install = () => files.Install(new AppCredentials(appId, installationId), TestKeys.PrivatePem, overwrite: false);
        var exception = install.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldContain("positive", StringComparison.Ordinal);
        Directory.Exists(files.Directory).ShouldBeFalse();
    }

    [Fact]
    public void An_invalid_key_writes_nothing_and_is_not_repeated()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var files = new CredentialFiles(Path.Combine(root.Path, "x"));

        // Act
        Action install = () => files.Install(new AppCredentials(1, 2), "-----BEGIN PRIVATE KEY-----\nQUJD\n-----END PRIVATE KEY-----\n", overwrite: false);
        var exception = install.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Message.ShouldNotContain("QUJD", StringComparison.Ordinal);
        Directory.Exists(files.Directory).ShouldBeFalse();
    }

    [Fact]
    public void A_failed_second_write_removes_the_key_the_first_write_created()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var files = new CredentialFiles(root.Path);
        Directory.CreateDirectory(files.SettingsPath);

        // Act
        Action install = () => files.Install(new AppCredentials(1, 2), TestKeys.PrivatePem, overwrite: false);
        var exception = install.ShouldThrow<IOException>();

        // Assert
        exception.ShouldNotBeNull();
        File.Exists(files.KeyPath).ShouldBeFalse();
        Directory.GetFiles(files.Directory).ShouldBeEmpty();
    }

    [Fact]
    public void Reading_a_key_file_returns_its_text()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Combine(root.Path, "k.pem");
        var pem = TestKeys.PrivatePem;
        File.WriteAllText(path, pem);

        // Act
        var text = CredentialFiles.ReadKeyFile(path);

        // Assert
        text.ShouldBe(pem);
    }

    [UnixTheory]
    [InlineData(0b111_101_101, "0755")]
    [InlineData(0b111_001_000, "0710")]
    [InlineData(0b111_000_001, "0701")]
    [InlineData(0b010_111_101_000, "2750")]
    public void An_existing_directory_that_others_can_use_is_refused_with_overwrite_too(int mode, string expected)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var files = new CredentialFiles(root.Path);
        File.SetUnixFileMode(root.Path, (UnixFileMode)mode);

        // Act
        Action install = () => files.Install(new AppCredentials(1, 2), TestKeys.PrivatePem, overwrite: true);
        var exception = install.ShouldThrow<GitHubAppException>();

        // Assert
        exception.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
        Directory.GetFileSystemEntries(root.Path).ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData(0b111_000_000)]
    [InlineData(0b010_111_000_000)]
    [InlineData(0b001_111_000_000)]
    public void An_existing_owner_only_directory_is_accepted_and_reported_clean(int mode)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var files = new CredentialFiles(root.Path);
        File.SetUnixFileMode(root.Path, (UnixFileMode)mode);

        // Act
        files.Install(new AppCredentials(1, 2), TestKeys.PrivatePem, overwrite: false);

        // Assert
        files.KeyPath.ShouldExistAsFile();
        files.Inspect().ShouldNotContain(static finding => finding.IsProblem);
    }
}
