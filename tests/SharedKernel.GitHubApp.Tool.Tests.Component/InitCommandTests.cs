using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests the <c>init</c> and <c>status</c> commands.</summary>
/// <summary>Tests and helpers of the GitHub App library.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class InitCommandTests
{
    [Fact]
    public async Task Init_previews_by_default_and_writes_nothing()
    {
        // Arrange
        using var tool = new ToolHarness();
        var key = tool.WriteKey();

        // Act
        var result = await tool.Run("init", "--directory", tool.Credentials, "--app-id", "11", "--installation-id", "22", "--private-key", key);

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("Preview only", StringComparison.Ordinal);
        result.Output.ShouldContain("create directory", StringComparison.Ordinal);
        Directory.Exists(tool.Credentials).ShouldBeFalse();
        File.Exists(key).ShouldBeTrue();
    }

    [UnixFact]
    public async Task Init_with_force_writes_private_files_and_prints_no_key_material()
    {
        // Arrange
        using var tool = new ToolHarness();
        var key = tool.WriteKey();

        // Act
        var result = await tool.Run("init", "--directory", tool.Credentials, "--app-id", "11", "--installation-id", "22", "--private-key", key, "--force");

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldNotContain("PRIVATE KEY", StringComparison.Ordinal);
        result.Error.ShouldBeEmpty();
        File.GetUnixFileMode(tool.Credentials).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.GetUnixFileMode(Path.Combine(tool.Credentials, "github-app.pem")).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.GetUnixFileMode(Path.Combine(tool.Credentials, "github-app.json")).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.Exists(key).ShouldBeTrue();
        var status = await tool.Run("status", "--directory", tool.Credentials);
        status.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task Move_removes_the_source_after_the_write()
    {
        // Arrange
        using var tool = new ToolHarness();
        var key = tool.WriteKey();

        // Act
        var result = await tool.Run("init", "--directory", tool.Credentials, "--app-id", "11", "--installation-id", "22", "--private-key", key, "--force", "--move");

        // Assert
        result.ExitCode.ShouldBe(0);
        File.Exists(key).ShouldBeFalse();
        File.Exists(Path.Combine(tool.Credentials, "github-app.pem")).ShouldBeTrue();
    }

    [Fact]
    public async Task Move_from_the_destination_key_is_refused_and_keeps_the_key()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        var key = Path.Combine(tool.Credentials, "github-app.pem");

        // Act
        var result = await tool.Run("init", "--directory", tool.Credentials, "--app-id", "11", "--installation-id", "22", "--private-key", key, "--force", "--move");

        // Assert
        result.ExitCode.ShouldBe(78);
        File.Exists(key).ShouldBeTrue();
    }

    [Fact]
    public async Task An_invalid_key_writes_nothing_and_is_not_echoed()
    {
        // Arrange
        using var tool = new ToolHarness();
        var key = tool.InWork("bad.pem");
        await File.WriteAllTextAsync(key, "-----BEGIN PRIVATE KEY-----\nQUJDREVGRw==\n-----END PRIVATE KEY-----\n", TestContext.Current.CancellationToken);

        // Act
        var result = await tool.Run("init", "--directory", tool.Credentials, "--app-id", "11", "--installation-id", "22", "--private-key", key, "--force");

        // Assert
        result.ExitCode.ShouldBe(66);
        result.Error.ShouldNotContain("QUJDREVGRw", StringComparison.Ordinal);
        Directory.Exists(tool.Credentials).ShouldBeFalse();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("abc")]
    [InlineData("1,000")]
    [InlineData("")]
    public async Task IDs_that_are_not_positive_integers_are_parse_errors(string id)
    {
        // Arrange
        using var tool = new ToolHarness();
        var key = tool.WriteKey();

        // Act
        var result = await tool.Run("init", "--directory", tool.Credentials, "--app-id", id, "--installation-id", "22", "--private-key", key, "--force");

        // Assert
        result.ExitCode.ShouldNotBe(0);
        Directory.Exists(tool.Credentials).ShouldBeFalse();
    }

    [Fact]
    public async Task Existing_files_need_force_and_a_missing_source_is_an_error()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        var key = tool.WriteKey();

        // Act
        var existing = await tool.Run("init", "--directory", tool.Credentials, "--app-id", "1", "--installation-id", "2", "--private-key", key);
        var missing = await tool.Run("init", "--directory", tool.Credentials, "--app-id", "1", "--installation-id", "2", "--private-key", tool.InWork("none.pem"), "--force");

        // Assert
        existing.ExitCode.ShouldBe(78);
        existing.Error.ShouldContain("already exists", StringComparison.Ordinal);
        missing.ExitCode.ShouldBe(66);
        var settings = await File.ReadAllTextAsync(Path.Combine(tool.Credentials, "github-app.json"), TestContext.Current.CancellationToken);
        settings.ShouldContain("\"appId\": 11", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_failed_write_leaves_no_key_behind()
    {
        // Arrange
        using var tool = new ToolHarness();
        var key = tool.WriteKey();
        var directory = tool.InWork("creds");
        Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Directory.CreateDirectory(Path.Combine(directory, "github-app.json"));

        // Act
        var result = await tool.Run("init", "--app-id", "1", "--installation-id", "2", "--private-key", key, "--directory", directory, "--force");

        // Assert
        result.ExitCode.ShouldBe(2);
        File.Exists(Path.Combine(directory, "github-app.pem")).ShouldBeFalse();
    }

    [UnixFact]
    public async Task Status_fails_on_a_wide_mode_and_on_missing_files()
    {
        // Arrange
        using var tool = new ToolHarness();
        var missing = await tool.Run("status", "--directory", tool.Credentials);
        tool.Install();
        File.SetUnixFileMode(Path.Combine(tool.Credentials, "github-app.pem"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);

        // Act
        var wide = await tool.Run("status", "--directory", tool.Credentials);

        // Assert
        missing.ExitCode.ShouldBe(1);
        wide.ExitCode.ShouldBe(1);
        wide.Output.ShouldContain("problem: key file: mode 0640 is wider than 0600", StringComparison.Ordinal);
        wide.Output.ShouldNotContain("BEGIN", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_existing_directory_that_others_can_use_is_refused_and_no_key_is_written(bool force)
    {
        // Arrange
        using var tool = new ToolHarness();
        var key = tool.WriteKey();
        Directory.CreateDirectory(tool.Credentials);
        File.SetUnixFileMode(tool.Credentials, (UnixFileMode)0b111_101_101);
        string[] write = force ? ["--force", "--move"] : [];

        // Act
        var result = await tool.Run(["init", "--directory", tool.Credentials, "--app-id", "11", "--installation-id", "22", "--private-key", key, .. write]);

        // Assert
        result.ExitCode.ShouldBe(78, result.Output + result.Error);
        result.Error.ShouldContain("has mode 0755", StringComparison.Ordinal);
        result.Output.ShouldBeEmpty();
        Directory.GetFileSystemEntries(tool.Credentials).ShouldBeEmpty();
        key.ShouldExistAsFile();
    }

    [UnixTheory]
    [InlineData("", true)]
    [InlineData("/", true)]
    [InlineData("", false)]
    public async Task A_directory_that_is_a_symbolic_link_is_refused_and_no_key_is_written(string suffix, bool targetExists)
    {
        // Arrange
        using var tool = new ToolHarness();
        var key = tool.WriteKey();
        var target = Path.Combine(tool.Home, "target");
        if (targetExists)
        {
            Directory.CreateDirectory(target, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var link = Path.Combine(tool.Home, "link");
        Directory.CreateSymbolicLink(link, target);

        // Act
        var result = await tool.Run("init", "--directory", link + suffix, "--app-id", "11", "--installation-id", "22", "--private-key", key, "--force", "--move");
        var status = await tool.Run("status", "--directory", link + suffix);

        // Assert
        result.ExitCode.ShouldBe(78, result.Output + result.Error);
        result.Error.ShouldContain("is a symbolic link", StringComparison.Ordinal);
        Path.Combine(target, "github-app.pem").ShouldNotExistAsFile();
        key.ShouldExistAsFile();
        status.ExitCode.ShouldBe(1);
        status.Output.ShouldContain("problem: directory: '", StringComparison.Ordinal);
        status.Output.ShouldContain("is a symbolic link", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("init", "", "--app-id", "11", "--installation-id", "22", "--private-key", "downloaded.pem", "--force")]
    [InlineData("init", " \t", "--app-id", "11", "--installation-id", "22", "--private-key", "downloaded.pem", "--force")]
    [InlineData("status", "")]
    [InlineData("status", " \t")]
    public async Task A_blank_directory_is_refused(string command, string directory, params string[] rest)
    {
        // Arrange
        using var tool = new ToolHarness();
        var key = tool.WriteKey();

        // Act
        var result = await tool.Run([command, "--directory", directory, .. rest]);

        // Assert
        result.ExitCode.ShouldBe(1, result.Error);
        result.Error.ShouldContain("--directory requires a directory path.", StringComparison.Ordinal);
        Directory.GetFileSystemEntries(tool.WorkingDirectory).ShouldHaveSingleItem().ShouldBe(key);
    }

    [UnixFact]
    public async Task A_directory_that_inherits_the_set_group_ID_bit_can_be_written_again_and_has_a_clean_status()
    {
        // Arrange
        using var tool = new ToolHarness();
        var parent = Directory.CreateDirectory(Path.Combine(tool.Home, "parent")).FullName;
        File.SetUnixFileMode(parent, UnixFileMode.SetGroup | UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var directory = Path.Combine(parent, "credentials");
        string[] init = ["init", "--directory", directory, "--app-id", "11", "--installation-id", "22", "--private-key", tool.WriteKey(), "--force"];
        var first = await tool.Run(init);

        // Act
        var second = await tool.Run(init);
        var status = await tool.Run("status", "--directory", directory);

        // Assert
        first.ExitCode.ShouldBe(0, first.Error);
        second.ExitCode.ShouldBe(0, second.Error);
        status.ExitCode.ShouldBe(0, status.Output);
    }

    [SymbolicLinkTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task A_directory_below_a_symbolic_link_is_refused_and_no_key_is_written(bool force, bool outsideHome)
    {
        // Arrange
        using var tool = new ToolHarness();
        using var outside = new TemporaryDirectory();
        var root = outsideHome ? outside.Path : tool.Home;
        var key = tool.WriteKey();
        var target = Directory.CreateDirectory(Path.Combine(root, "target")).FullName;
        var link = Path.Combine(root, "link");
        Directory.CreateSymbolicLink(link, target);
        string[] write = force ? ["--force", "--move"] : [];

        // Act
        var result = await tool.Run(["init", "--directory", Path.Combine(link, "a", "b"), "--app-id", "11", "--installation-id", "22", "--private-key", key, .. write]);

        // Assert
        result.ExitCode.ShouldBe(78, result.Output + result.Error);
        result.Error.ShouldContain($"'{link}' is a symbolic link", StringComparison.Ordinal);
        result.Output.ShouldBeEmpty();
        Directory.GetFileSystemEntries(target).ShouldBeEmpty();
        key.ShouldExistAsFile();
    }
}
