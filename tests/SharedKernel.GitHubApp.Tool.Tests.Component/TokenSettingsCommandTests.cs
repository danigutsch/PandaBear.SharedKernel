using System.Net;
using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests <c>token --config</c>: the settings file, the rules of the token path, and the proof of the written file.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class TokenSettingsCommandTests
{
    private const UnixFileMode OwnerFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode OwnerDirectory = OwnerFile | UnixFileMode.UserExecute;

    [UnixFact]
    public async Task The_settings_name_the_scope_and_the_token_goes_to_an_owner_only_file_in_an_owner_only_directory()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--config", tool.WriteSettings());
        var written = await File.ReadAllTextAsync(tool.TokenFile, TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldContain(tool.TokenFile, StringComparison.Ordinal);
        result.Output.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        result.Error.ShouldBeEmpty();
        written.ShouldBe(FakeGitHub.Secret + "\n");
        File.GetUnixFileMode(tool.TokenFile).ShouldBe(OwnerFile);
        File.GetUnixFileMode(Path.GetDirectoryName(tool.TokenFile)!).ShouldBe(OwnerDirectory);
        var body = tool.GitHub.Calls(HttpMethod.Post, "/app/installations/").ShouldHaveSingleItem().Body.ShouldNotBeNull();
        body.ShouldContain("\"repositories\":[\"Sample.Repository\",\"other-repository\"]", StringComparison.Ordinal);
        body.ShouldContain("\"pull_requests\":\"write\"", StringComparison.Ordinal);
        body.ShouldContain("\"contents\":\"write\"", StringComparison.Ordinal);
        body.ShouldContain("\"metadata\":\"read\"", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("""{"version":2,"repositories":["a"],"permissions":{"contents":"read"},"tokenFile":"~/.cache/github-app/token"}""")]
    [InlineData("""{"repositories":["a"],"permissions":{"contents":"read"},"tokenFile":"~/.cache/github-app/token"}""")]
    [InlineData("""{"version":1,"repositories":[],"permissions":{"contents":"read"},"tokenFile":"~/.cache/github-app/token"}""")]
    [InlineData("""{"version":1,"repositories":null,"permissions":{"contents":"read"},"tokenFile":"~/.cache/github-app/token"}""")]
    [InlineData("""{"version":1,"repositories":[null],"permissions":{"contents":"read"},"tokenFile":"~/.cache/github-app/token"}""")]
    [InlineData("""{"version":1,"repositories":["owner/name"],"permissions":{"contents":"read"},"tokenFile":"~/.cache/github-app/token"}""")]
    [InlineData("""{"version":1,"repositories":["--all-repositories"],"permissions":{"contents":"read"},"tokenFile":"~/.cache/github-app/token"}""")]
    [InlineData("""{"version":1,"repositories":["a","b","A"],"permissions":{"contents":"read"},"tokenFile":"~/.cache/github-app/token"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{},"tokenFile":"~/.cache/github-app/token"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":"rw"},"tokenFile":"~/.cache/github-app/token"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":null},"tokenFile":"~/.cache/github-app/token"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents=write":"write"},"tokenFile":"~/.cache/github-app/token"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":"read,metadata=read"},"tokenFile":"~/.cache/github-app/token"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":"read","contents":"write"},"tokenFile":"~/.cache/github-app/token"}""")]
    [InlineData("""{"version":1,"allRepositories":true,"repositories":["a"],"permissions":{"contents":"read"},"tokenFile":"~/.cache/github-app/token"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":"read"}}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":"read"},"tokenFile":""}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":"read"},"tokenFile":"cache/github-app/token"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":"read"},"tokenFile":"./token"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":"read"},"tokenFile":"~/token"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":"read"},"tokenFile":"~/.cache/../.ssh/token"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":"read"},"tokenFile":"~/.cache/./github-app/token"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":"read"},"tokenFile":"/tmp/github-app/token"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":"read"},"tokenFile":"/dev/shm/github-app/token"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":"read"},"tokenFile":"~/.cache/github-app/token/"}""")]
    [InlineData("""{"version":1,"repositories":["a"],"permissions":{"contents":"read"},"tokenFile":"~/.local/share/github-app/token"}""")]
    [InlineData("not JSON")]
    public async Task Unsafe_settings_are_refused_with_the_exit_code_that_is_not_retried(string json)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--config", tool.WriteSettings(json));

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        result.Output.ShouldBeEmpty();
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
        Directory.Exists(Path.Combine(tool.Home, ".cache")).ShouldBeFalse("refused settings must create nothing");
    }

    [UnixTheory]
    [InlineData(500, 0)]
    [InlineData(501, 78)]
    public async Task At_most_the_repositories_of_one_token_request_are_accepted(int count, int expected)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        var names = string.Join(',', Enumerable.Range(0, count).Select(static index => $"\"repository-{index}\""));
        var settings = tool.WriteSettings(ToolHarness.Settings.Replace("\"Sample.Repository\",\"other-repository\"", names, StringComparison.Ordinal));

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--config", settings);

        // Assert
        result.ExitCode.ShouldBe(expected, result.Error);
    }

    [UnixFact]
    public async Task A_missing_settings_file_is_not_retried()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--config", Path.Combine(tool.Home, "absent.json"));

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        result.Error.ShouldContain("does not exist", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData("--permissions", "contents=read")]
    [InlineData("--repository", "a")]
    [InlineData("--all-repositories")]
    [InlineData("--output", "token")]
    public async Task Settings_together_with_an_option_that_they_replace_are_refused(params string[] option)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var result = await tool.Run(["token", "--directory", tool.Credentials, "--config", tool.WriteSettings(), .. option]);

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        result.Error.ShouldContain("--config", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_directory_to_refuse_needs_settings()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--all-repositories", "--refuse-under", tool.Home);

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        result.Error.ShouldContain("--refuse-under", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData("~/.cache/github-app/token", ".cache")]
    [InlineData("~/.cache/github-app/token", ".cache/github-app")]
    [InlineData("~/.cache/github-app/token", ".cache/github-app/token")]
    [InlineData("~/.cache/github-app/token", ".cache/github-app/")]
    [InlineData("~/hidden-twice/token", "elsewhere", "hidden-twice")]
    public async Task A_token_file_under_a_directory_that_the_caller_names_is_refused(string tokenFile, params string[] refused)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        var settings = tool.WriteSettings(ToolHarness.Settings.Replace("~/.cache/github-app/token", tokenFile, StringComparison.Ordinal));
        var options = refused.SelectMany(directory => new[] { "--refuse-under", Path.Combine(tool.Home, directory) });

        // Act
        var result = await tool.Run(["token", "--directory", tool.Credentials, "--config", settings, .. options]);

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        result.Error.ShouldContain("must not be under", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_token_file_beside_a_refused_directory_of_a_longer_name_is_accepted()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--config", tool.WriteSettings(), "--refuse-under", Path.Combine(tool.Home, ".cache", "github"), "--refuse-under", "relative");

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
    }

    [UnixFact]
    public async Task The_credential_directory_is_refused_as_a_token_location_without_being_named_again()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        var settings = tool.WriteSettings(ToolHarness.Settings.Replace("~/.cache/github-app/token", "~/.local/share/github-app/token", StringComparison.Ordinal));

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--config", settings);

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        result.Error.ShouldContain("must not be under", StringComparison.Ordinal);
        File.Exists(Path.Combine(tool.Credentials, "token")).ShouldBeFalse("a token must never land beside the private key");
    }

    [UnixTheory]
    [InlineData("~/.local/share/token")]
    [InlineData("~/.local/share/github-app/token")]
    public async Task A_token_directory_that_holds_the_credential_directory_is_refused(string tokenFile)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        var settings = tool.WriteSettings(ToolHarness.Settings.Replace("~/.cache/github-app/token", tokenFile, StringComparison.Ordinal));

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--config", settings);

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
        Directory.GetFiles(Path.Combine(tool.Home, ".local"), "token", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_token_file_that_is_a_directory_is_refused_before_any_request()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        Directory.CreateDirectory(tool.TokenFile, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.SetUnixFileMode(Path.GetDirectoryName(tool.TokenFile)!, OwnerDirectory);

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--config", tool.WriteSettings());

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_token_file_with_a_null_character_is_refused_in_one_line()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        var settings = tool.WriteSettings(ToolHarness.Settings.Replace("~/.cache/github-app/token", "~/t/a\\u0000b", StringComparison.Ordinal));

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--config", settings);

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        result.Error.Trim().Split('\n').ShouldHaveSingleItem();
    }

    [SymbolicLinkTheory]
    [InlineData("~/x/github-app/token", "x", "hidden")]
    [InlineData("~/.cache/github-app/token", ".cache/github-app", "elsewhere")]
    [InlineData("~/.cache/github-app/token", ".cache/github-app/token", "elsewhere/token")]
    public async Task A_symbolic_link_in_the_token_path_is_refused_and_nothing_is_written_behind_it(string tokenFile, string link, string target)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        var hidden = Directory.CreateDirectory(Path.Combine(tool.Home, "hidden", "github-app")).FullName;
        var elsewhere = Directory.CreateDirectory(Path.Combine(tool.Home, "elsewhere")).FullName;
        await File.WriteAllTextAsync(Path.Combine(elsewhere, "token"), "", TestContext.Current.CancellationToken);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(tool.Home, link))!);
        File.CreateSymbolicLink(Path.Combine(tool.Home, link), Path.Combine(tool.Home, target));
        var settings = tool.WriteSettings(ToolHarness.Settings.Replace("~/.cache/github-app/token", tokenFile, StringComparison.Ordinal));

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--config", settings);

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        result.Error.ShouldContain(Path.GetFullPath(link, tool.Home) + "' is a symbolic link", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
        Directory.EnumerateFileSystemEntries(hidden).ShouldBeEmpty();
        new FileInfo(Path.Combine(elsewhere, "token")).Length.ShouldBe(0);
    }

    [UnixTheory]
    [InlineData(UnixFileMode.GroupRead | UnixFileMode.GroupExecute)]
    [InlineData(UnixFileMode.OtherExecute)]
    [InlineData(UnixFileMode.GroupWrite)]
    [InlineData(UnixFileMode.SetGroup | UnixFileMode.GroupRead | UnixFileMode.GroupExecute)]
    public async Task A_token_directory_that_group_or_others_can_use_is_refused_before_any_request(UnixFileMode extra)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        var directory = Directory.CreateDirectory(Path.GetDirectoryName(tool.TokenFile)!).FullName;
        File.SetUnixFileMode(directory, OwnerDirectory | extra);

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--config", tool.WriteSettings());

        // Assert
        result.ExitCode.ShouldBe(78, result.Error);
        result.Error.ShouldContain("0700", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
        tool.TokenFile.ShouldNotExistAsFile();
    }

    [UnixFact]
    public async Task A_token_directory_that_cannot_be_created_may_pass_later_and_sends_no_request()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        await File.WriteAllTextAsync(Path.Combine(tool.Home, ".cache"), "", TestContext.Current.CancellationToken);

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--config", tool.WriteSettings());

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData(HttpStatusCode.UnprocessableEntity, 77)]
    [InlineData(HttpStatusCode.BadGateway, 75)]
    public async Task A_request_that_fails_leaves_the_previous_token_file_untouched(HttpStatusCode status, int expected)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        tool.WriteHomeToken(ToolHarness.Now.AddMinutes(-30));
        tool.GitHub.TokenStatus = status;

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--config", tool.WriteSettings());

        // Assert
        result.ExitCode.ShouldBe(expected, result.Error);
        File.GetLastWriteTimeUtc(tool.TokenFile).ShouldBe(ToolHarness.Now.AddMinutes(-30).UtcDateTime);
        result.Error.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_run_replaces_a_token_file_that_others_could_read_with_an_owner_only_one()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        tool.WriteHomeToken(ToolHarness.Now.AddMinutes(-30));
        await File.WriteAllTextAsync(tool.TokenFile, "ghs_old\n", TestContext.Current.CancellationToken);
        File.SetUnixFileMode(tool.TokenFile, OwnerFile | UnixFileMode.OtherRead);

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--config", tool.WriteSettings());
        var written = await File.ReadAllTextAsync(tool.TokenFile, TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        written.ShouldBe(FakeGitHub.Secret + "\n");
        File.GetUnixFileMode(tool.TokenFile).ShouldBe(OwnerFile);
        Directory.GetFileSystemEntries(Path.GetDirectoryName(tool.TokenFile)!).ShouldHaveSingleItem();
    }

    [UnixTheory]
    [InlineData(UnixFileMode.SetGroup)]
    [InlineData(UnixFileMode.StickyBit)]
    public async Task A_token_directory_with_a_special_bit_and_no_permission_for_others_is_accepted_and_reported_clean(UnixFileMode extra)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        File.SetUnixFileMode(Directory.CreateDirectory(Path.GetDirectoryName(tool.TokenFile)!).FullName, OwnerDirectory | extra);

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--config", tool.WriteSettings());
        File.SetLastWriteTimeUtc(tool.TokenFile, ToolHarness.Now.UtcDateTime);
        var status = await tool.Run("status", "--token-file", tool.TokenFile);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        status.ExitCode.ShouldBe(0, status.Output);
    }
}
