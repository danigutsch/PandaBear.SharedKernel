using System.Net;
using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests <c>token --output</c> and the commands that take <c>--token-file</c> instead of the credential files.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class TokenFileCommandTests
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    [UnixFact]
    public async Task Output_writes_an_owner_only_file_and_prints_no_token()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=write,metadata=read", "--repository", "r", "--output", "token");

        var written = await File.ReadAllTextAsync(tool.InWork("token"), TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain(tool.InWork("token"), StringComparison.Ordinal);
        result.Output.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        result.Error.ShouldBeEmpty();
        written.ShouldBe(FakeGitHub.Secret + "\n");
        File.GetUnixFileMode(tool.InWork("token")).ShouldBe(OwnerOnly);
    }

    [UnixFact]
    public async Task Output_replaces_an_existing_file_whole_and_leaves_no_temporary_file()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        tool.WriteTokenFile("ghs_old\n", OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--all-repositories", "--output", tool.InWork("token"));
        var written = await File.ReadAllTextAsync(tool.InWork("token"), TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0);
        written.ShouldBe(FakeGitHub.Secret + "\n");
        File.GetUnixFileMode(tool.InWork("token")).ShouldBe(OwnerOnly);
        Directory.GetFileSystemEntries(tool.WorkingDirectory).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Output_into_a_missing_directory_fails_without_the_token()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var result = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--all-repositories", "--output", "missing/token");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldBeEmpty();
        result.Error.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        Directory.Exists(tool.InWork("missing")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_blank_output_or_token_file_path_is_refused_before_any_request()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var output = await tool.Run("token", "--directory", tool.Credentials, "--permissions", "contents=read", "--all-repositories", "--output", " ");
        var tokenFile = await tool.Run("verify-live", "--repo", "o/r", "--token-file", " ", "--force");

        // Assert
        output.ExitCode.ShouldBe(78);
        output.Error.ShouldContain("--output requires a file path.", StringComparison.Ordinal);
        tokenFile.ExitCode.ShouldNotBe(0);
        tokenFile.Error.ShouldContain("--token-file requires a file path.", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task Publish_with_a_token_file_opens_no_credential_file_and_mints_nothing()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new TemporaryGitRepository();
        await repository.Initialize(ct);
        await repository.Commit("keep.txt", "k\n", "chore: base", ct);
        await repository.Commit("a.txt", "a\n", "feat: add a", ct);
        using var tool = new ToolHarness { WorkingDirectory = repository.RootPath };
        var tokenFile = Path.Combine(tool.Home, "token");
        await File.WriteAllTextAsync(tokenFile, $"  {FakeGitHub.Secret} \n\n", ct);
        File.SetUnixFileMode(tokenFile, OwnerOnly);

        // Act
        var result = await tool.Run("publish", "--repo", "o/r", "--branch", "feature/a", "--base", "HEAD~1", "--head", "HEAD", "--token-file", tokenFile, "--force");

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("as " + FakeGitHub.RemoteOid(0), StringComparison.Ordinal);
        result.Output.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        result.Error.ShouldBeEmpty();
        Directory.Exists(tool.Credentials).ShouldBeFalse();
        tool.GitHub.Calls(HttpMethod.Post, "/app/installations/").ShouldBeEmpty();
        tool.GitHub.Handler.Requests.ShouldAllSatisfy(static request => request.Message.Headers.Authorization!.Parameter.ShouldBe(FakeGitHub.Secret));
    }

    [UnixFact]
    public async Task Verify_live_with_a_token_file_opens_no_credential_file_and_mints_nothing()
    {
        // Arrange
        using var tool = new ToolHarness();
        var tokenFile = tool.WriteTokenFile(FakeGitHub.Secret + "\n", OwnerOnly);

        // Act
        var result = await tool.Run("verify-live", "--repo", "o/r", "--token-file", tokenFile, "--force");

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("Verified:", StringComparison.Ordinal);
        result.Output.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        Directory.Exists(tool.Credentials).ShouldBeFalse();
        tool.GitHub.Calls(HttpMethod.Post, "/app/installations/").ShouldBeEmpty();
        tool.GitHub.Handler.Requests.ShouldNotBeEmpty();
    }

    [UnixTheory]
    [InlineData("publish", "--branch", "feature/a", "--base", "HEAD", "--head", "HEAD")]
    [InlineData("publish", "--branch", "feature/a", "--base", "HEAD", "--head", "HEAD", "--force")]
    [InlineData("merge", "--branch", "feature/a", "--from", "feature/b")]
    [InlineData("merge", "--branch", "feature/a", "--from", "feature/b", "--force")]
    [InlineData("verify-live")]
    [InlineData("verify-live", "--force")]
    public async Task A_token_file_together_with_a_directory_is_refused_before_any_request(string command, params string[] rest)
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        var tokenFile = tool.WriteTokenFile(FakeGitHub.Secret + "\n", OwnerOnly);

        // Act
        var result = await tool.Run([command, "--repo", "o/r", "--token-file", tokenFile, "--directory", tool.Credentials, .. rest]);

        // Assert
        result.ExitCode.ShouldBe(78);
        result.Output.ShouldBeEmpty();
        result.Error.ShouldContain("--token-file or --directory, not both", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData(null, 0b110_000_000, "does not exist")]
    [InlineData("", 0b110_000_000, "does not hold one token")]
    [InlineData("\n \n", 0b110_000_000, "does not hold one token")]
    [InlineData("ghs_secrettoken\n", 0b000_000_000, "cannot be read")]
    [InlineData("ghs_secrettoken\n", 0b110_100_000, "wider than 0600")]
    [InlineData("ghs_secrettoken\n", 0b110_000_100, "wider than 0600")]
    public async Task A_bad_token_file_fails_before_any_request(string? content, int mode, string expected)
    {
        // Arrange
        using var tool = new ToolHarness();
        var tokenFile = content is null ? tool.InWork("token") : tool.WriteTokenFile(content, (UnixFileMode)mode);

        // Act
        var result = await tool.Run("verify-live", "--repo", "o/r", "--token-file", tokenFile, "--force");

        // Assert
        result.ExitCode.ShouldBe(66);
        result.Error.ShouldContain(expected, StringComparison.Ordinal);
        result.Error.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        result.Output.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData(HttpStatusCode.Unauthorized, "HTTP 401")]
    [InlineData(HttpStatusCode.Forbidden, "HTTP 403")]
    [InlineData(HttpStatusCode.NotFound, "HTTP 404")]
    public async Task A_refused_token_file_names_the_status_code_and_hints_at_a_refresh(HttpStatusCode status, string expected)
    {
        // Arrange
        using var tool = new ToolHarness();
        var tokenFile = tool.WriteTokenFile(FakeGitHub.Secret + "\n", OwnerOnly);
        tool.GitHub.Refusal = status;

        // Act
        var result = await tool.Run("verify-live", "--repo", "o/r", "--token-file", tokenFile, "--force", "--keep");

        // Assert
        result.ExitCode.ShouldBe(77);
        result.Error.ShouldContain(expected, StringComparison.Ordinal);
        result.Error.ShouldContain("refresh the token file", StringComparison.Ordinal);
        result.Error.ShouldContain(tokenFile, StringComparison.Ordinal);
        result.Error.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        result.Output.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_publish_with_a_token_file_hints_at_a_refresh_and_a_minted_token_does_not()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new TemporaryGitRepository();
        await repository.Initialize(ct);
        await repository.Commit("keep.txt", "k\n", "chore: base", ct);
        await repository.Commit("a.txt", "a\n", "feat: add a", ct);
        using var tool = new ToolHarness { WorkingDirectory = repository.RootPath };
        tool.Install();
        var tokenFile = Path.Combine(tool.Home, "token");
        TokenFile.Write(tokenFile, FakeGitHub.Secret);
        tool.GitHub.Refusal = HttpStatusCode.NotFound;

        // Act
        var withFile = await tool.Run("publish", "--repo", "o/r", "--branch", "feature/a", "--base", "HEAD~1", "--head", "HEAD", "--token-file", tokenFile, "--force");
        var minted = await tool.Run("publish", "--directory", tool.Credentials, "--repo", "o/r", "--branch", "feature/a", "--base", "HEAD~1", "--head", "HEAD", "--force");

        // Assert
        withFile.ExitCode.ShouldBe(77);
        withFile.Error.ShouldContain("HTTP 404", StringComparison.Ordinal);
        withFile.Error.ShouldContain("refresh the token file", StringComparison.Ordinal);
        withFile.Error.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        minted.ExitCode.ShouldBe(77);
        minted.Error.ShouldContain("HTTP 404", StringComparison.Ordinal);
        minted.Error.ShouldNotContain("refresh the token file", StringComparison.Ordinal);
    }
}
