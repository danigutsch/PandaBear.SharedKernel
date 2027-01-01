namespace SharedKernel.CI.Tool.Tests;

/// <summary>Guards the <c>--forge</c> option that names the forge of <c>prune-prereleases</c>, <c>stage-candidate</c> and <c>adopt-candidate</c>.</summary>
[TestScope(TestScope.Component)]
public sealed class ForgeOptionTests
{
    [Theory]
    [InlineData("http://forge.example")]
    [InlineData("forge.example")]
    [InlineData("https://user:secret@forge.example")]
    public async Task A_forge_address_that_is_not_plain_and_secure_fails_to_parse(string server)
    {
        // Arrange
        using var api = new FakeGitHubReleasesApi();

        // Act
        var result = await PrereleasePruningRuns.RunWithoutForge(api, ["--keep", "1", "--forge", server]);

        // Assert
        result.ExitCode.ShouldNotBe(0);
        result.Error.ShouldContain("--forge requires github or the absolute HTTPS address of a Forgejo instance", StringComparison.Ordinal);
        api.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Forced_pruning_on_forgejo_without_its_token_sends_no_request()
    {
        // Arrange
        using var api = new FakeGitHubReleasesApi();

        // Act
        var result = await PrereleasePruningRuns.RunWithoutForge(api, ["--keep", "1", "--force", "--forge", "https://forge.example"]);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain(
            "Set FORGEJO_TOKEN to a token that may delete the releases of " + FakeGitHubReleasesApi.Repository + "; --force sent no request.", StringComparison.Ordinal);
        api.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Pruning_on_forgejo_lists_through_the_forgejo_API()
    {
        // Arrange
        using var api = new FakeGitHubReleasesApi();

        // Act
        var result = await PrereleasePruningRuns.RunWithoutForge(api, ["--keep", "1", "--forge", "https://forge.example"]);

        // Assert
        result.ExitCode.ShouldBe(2);
        api.Requests.ShouldHaveSingleItem().Uri.ToString().ShouldBe(
            "https://forge.example/api/v1/repos/" + FakeGitHubReleasesApi.Repository + "/releases?limit=50&page=1");
    }

    [Fact]
    public async Task Staging_from_forgejo_requires_a_repository()
    {
        // Arrange
        using var scope = new CandidateStagingScope();

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Base, [.. scope.Arguments(), "--forge", "https://forge.example"], new ProcessLog().Run, TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldNotBe(0);
        result.Error.ShouldContain("Option '--forge' requires '--repository'.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pruning_without_a_forge_fails_and_sends_no_request()
    {
        // Arrange
        using var api = new FakeGitHubReleasesApi();

        // Act
        var result = await PrereleasePruningRuns.RunWithoutForge(api, ["--keep", "1"]);

        // Assert
        result.ExitCode.ShouldNotBe(0);
        result.Error.ShouldContain("Option '--forge' is required.", StringComparison.Ordinal);
        api.Requests.ShouldBeEmpty("no forge is the default, so nothing may be asked of GitHub");
    }

    [Fact]
    public async Task Staging_from_a_repository_without_a_forge_fails()
    {
        // Arrange
        using var scope = new CandidateStagingScope();
        string[] arguments = ["stage-candidate", "--pin", scope.PinPath, "--output", scope.Output, "--repository", CandidateStagingScope.Repository, "--root", scope.Root];

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Base, arguments, new ProcessLog().Run, TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldNotBe(0);
        result.Error.ShouldContain("Option '--repository' requires '--forge'.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Adopting_without_a_forge_fails_and_downloads_nothing()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();

        // Act
        var result = await consumer.AdoptWithoutForge(TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldNotBe(0);
        result.Error.ShouldContain("Option '--forge' is required.", StringComparison.Ordinal);
        consumer.Server.Addresses.ShouldBeEmpty("no forge is the default, so no release may be read");
    }

    [Fact]
    public async Task A_command_that_works_only_on_forgejo_refuses_github()
    {
        // Arrange
        using var scope = new RepositoryTestScope();
        string[] arguments =
        [
            "find-green-tree", "--forge", "github", "--repository", "owner/name", "--event", "push",
            "--sha", "0123456789abcdef0123456789abcdef01234567", "--context", "ci", "--root", scope.Root,
        ];

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, arguments, new ProcessLog().Run, TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldNotBe(0);
        result.Error.ShouldContain("--forge names a GitHub forge, and this command works only on Forgejo.", StringComparison.Ordinal);
    }
}
