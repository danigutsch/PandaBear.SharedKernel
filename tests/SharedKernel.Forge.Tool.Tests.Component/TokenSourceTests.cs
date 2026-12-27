namespace SharedKernel.Forge.Tool.Tests.Component;

/// <summary>Guards where the <c>forge</c> command line takes its token from, and that the token goes nowhere else.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class TokenSourceTests
{
    [Fact]
    public async Task The_variable_wins_and_git_is_not_asked()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Token = "from-variable";
        scenario.Credential = "password=from-git\n";
        scenario.EnqueueOneGreenPullRequest(5);

        // Act
        var run = await scenario.Run("train");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldStartWith("owner/name at https://forge.example/: token from FORGEJO_TOKEN\n", StringComparison.Ordinal);
        scenario.CredentialQueries.ShouldBeEmpty();
        scenario.Forgejo.Requests[0].Message.Headers.Authorization.ShouldNotBeNull().Parameter.ShouldBe("from-variable");
    }

    [Fact]
    public async Task The_variable_is_not_sent_to_a_forge_that_only_the_remote_names()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        await scenario.CloneOf("https://elsewhere.example/team/project.git");
        scenario.Token = "from-variable";
        scenario.EnqueueOneGreenPullRequest(5);

        // Act
        var run = await scenario.RunInClone("train");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldStartWith("team/project at https://elsewhere.example/: no token\n", StringComparison.Ordinal);
        scenario.Forgejo.Requests.ShouldAllSatisfy(
            static request => request.Message.Headers.Authorization.ShouldBeNull(),
            "the variable names no host, so only --forgejo says which instance receives it");
        scenario.CredentialQueries.ShouldHaveSingleItem().Input.ShouldBe("protocol=https\nhost=elsewhere.example\n\n");
    }

    [Theory]
    [InlineData("https://forge.example", "protocol=https\nhost=forge.example\n\n")]
    [InlineData("https://forge.example:8443", "protocol=https\nhost=forge.example:8443\n\n")]
    public async Task Without_the_variable_the_git_credential_of_the_forge_is_the_token(string forge, string expectedQuery)
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Credential = "protocol=https\nhost=forge.example\nusername=someone\npassword=from-git\n";
        scenario.EnqueueOneGreenPullRequest(5);

        // Act
        var run = await scenario.RunInClone("train", "--forgejo", forge, "--repository", "owner/name");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldStartWith($"owner/name at {forge}/: token from the git credential of the forge\n", StringComparison.Ordinal);
        run.Output.ShouldNotContain("from-git", StringComparison.Ordinal);
        scenario.Forgejo.Requests[0].Message.Headers.Authorization.ShouldNotBeNull().Parameter.ShouldBe("from-git");
        var (start, input) = scenario.CredentialQueries.ShouldHaveSingleItem();
        input.ShouldBe(expectedQuery);
        start.ArgumentList.ShouldBe(["-c", "core.askPass=", "-c", "credential.interactive=false", "credential", "fill"], "git only reads, and no program is asked for a password");
        start.Environment["GCM_INTERACTIVE"].ShouldBe("0", "Git Credential Manager fails where it would otherwise open a prompt");
        start.Environment["GIT_TERMINAL_PROMPT"].ShouldBe("0", "a missing credential must fail and never prompt");
        start.Environment.Keys.ShouldNotContain("FORGEJO_TOKEN");
        start.WorkingDirectory.ShouldBe(scenario.Root);
    }

    [Fact]
    public async Task Without_any_token_a_preview_reads_the_forge_anonymously()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.EnqueueOneGreenPullRequest(5);

        // Act
        var run = await scenario.Run("train");

        // Assert
        run.ShouldSucceed();
        scenario.CredentialQueries.ShouldHaveSingleItem();
        scenario.Forgejo.Requests.ShouldAllSatisfy(static request => request.Message.Headers.Authorization.ShouldBeNull());
    }

    [Theory]
    [InlineData("password=\n")]
    [InlineData("password=from\u001bgit\n")]
    [InlineData("password=from-git\r\n")]
    [InlineData("username=someone\n")]
    public async Task A_credential_that_is_no_token_fails_the_run_and_is_not_shown(string credential)
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        scenario.Credential = credential;

        // Act
        var run = await scenario.Run("train");

        // Assert
        run.ShouldFail(2, "The git credential of https://forge.example/ holds no usable password: it is missing, empty or holds a control character. Correct what the credential helper answers, or set FORGEJO_TOKEN.\n");
        scenario.Forgejo.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_credential_helper_of_the_clone_answers_the_real_git()
    {
        // Arrange
        using var scenario = await ForgeToolScenario.Configured(TestContext.Current.CancellationToken);
        await scenario.CloneOf("ssh://git@forge.example:2222/team/project.git");
        await scenario.WithCredentialHelper("from-helper");
        scenario.EnqueueOneGreenPullRequest(5);

        // Act
        var run = await scenario.RunInClone("train");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldStartWith("team/project at https://forge.example/: token from the git credential of the forge\n", StringComparison.Ordinal);
        run.Output.ShouldNotContain("from-helper", StringComparison.Ordinal);
        scenario.Forgejo.Requests[0].Message.Headers.Authorization.ShouldNotBeNull().Parameter.ShouldBe("from-helper");
    }
}
