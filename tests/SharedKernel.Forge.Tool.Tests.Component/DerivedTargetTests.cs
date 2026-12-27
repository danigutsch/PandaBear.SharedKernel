namespace SharedKernel.Forge.Tool.Tests.Component;

/// <summary>Guards how the <c>forge</c> command line finds its forge and its repository in the clone it runs in.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class DerivedTargetTests
{
    [Theory]
    [InlineData("https://forge.example/team/project.git", "https://forge.example")]
    [InlineData("https://forge.example/team/project/", "https://forge.example")]
    [InlineData("https://someone@forge.example/team/project", "https://forge.example")]
    [InlineData("https://forge.example:8443/team/project.git", "https://forge.example:8443")]
    [InlineData("ssh://git@forge.example:2222/team/project.git", "https://forge.example")]
    [InlineData("ssh://forge.example/team/project", "https://forge.example")]
    [InlineData("git@forge.example:team/project.git", "https://forge.example")]
    [InlineData("forge.example:team/project", "https://forge.example")]
    public async Task The_remote_of_the_clone_names_the_forge_and_the_repository(string remote, string forge)
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        await scenario.CloneOf(remote);
        scenario.EnqueueOneGreenPullRequest(5);

        // Act
        var run = await scenario.RunInClone("train");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldStartWith($"team/project at {forge}/: no token\n", StringComparison.Ordinal);
        var request = scenario.Forgejo.Requests[0].Message.RequestUri.ShouldNotBeNull();
        request.GetLeftPart(UriPartial.Authority).ShouldBe(forge, "an SSH port says nothing about HTTPS, and an HTTPS port is kept");
        request.AbsolutePath.ShouldStartWith("/api/v1/repos/team/project/", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://forge.example/team/project.git")]
    [InlineData("git://forge.example/team/project.git")]
    [InlineData("/srv/git/project.git")]
    [InlineData("../project")]
    [InlineData("https://forge.example/sub/team/project.git")]
    [InlineData("https://forge.example/project.git")]
    [InlineData("https://forge.example/team/project?ref=main")]
    [InlineData("ssh://git@forge.example:2222/~team/project.git")]
    public async Task A_remote_that_names_no_repository_of_a_forge_is_refused_with_the_two_options(string remote)
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        await scenario.CloneOf(remote);

        // Act
        var run = await scenario.RunInClone("train");

        // Assert
        run.ShouldFail(2, "The URL of the Git remote 'origin' is not https://host/owner/name, ssh://host/owner/name or host:owner/name, so the forge cannot be read from it. Pass --forge and --repository.\n");
        scenario.Forgejo.Requests.ShouldBeEmpty();
        scenario.CredentialQueries.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("https://github.com/team/project.git")]
    [InlineData("git@github.com:team/project.git")]
    public async Task A_remote_on_github_is_refused_because_the_command_works_only_on_forgejo(string remote)
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        await scenario.CloneOf(remote);

        // Act
        var run = await scenario.RunInClone("train");

        // Assert
        run.ShouldFail(2, "The Git remote 'origin' is not on a Forgejo instance, and this command works only on Forgejo.\n");
        scenario.Forgejo.Requests.ShouldBeEmpty();
        scenario.CredentialQueries.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_clone_without_the_remote_is_refused_with_the_two_options()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);

        // Act
        var run = await scenario.RunInClone("stack", "view", "5");

        // Assert
        run.ShouldFail(2, "The Git remote 'origin' has no single URL, so the forge cannot be read from it. Pass --forge and --repository.\n");
        scenario.Forgejo.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(new[] { "--repository", "other/place" }, "other/place at https://forge.example/: no token\n")]
    [InlineData(new[] { "--forge", "https://web.example" }, "team/project at https://web.example/: no token\n")]
    public async Task An_option_wins_over_the_remote_and_the_other_value_is_still_read_from_it(string[] options, string expected)
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        await scenario.CloneOf("ssh://git@forge.example:2222/team/project.git");
        scenario.EnqueueOneGreenPullRequest(5);

        // Act
        var run = await scenario.RunInClone(["train", .. options]);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldStartWith(expected, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_detached_train_reads_the_forge_and_the_token_itself()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        await scenario.CloneOf("ssh://git@forge.example:2222/team/project.git");
        scenario.Credential = "password=from-git\n";

        // Act
        var run = await scenario.RunInClone("train", "--force", "--detach");

        // Assert
        run.ShouldSucceed();
        var log = Path.Combine(scenario.Root, ".git", "merge-train.log");
        scenario.Detached.ShouldHaveSingleItem().ShouldBe(
            ["train", "--force", "--root", scenario.Root, "--hours", "3", "--interval", "60", "--log", log],
            "an option that was not given is not invented, so the train decides as this command did, and the token is no argument");
    }
}
