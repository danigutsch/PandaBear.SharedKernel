using System.Net;
using System.Runtime.Versioning;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Exercises the <c>signing</c> commands from the command line.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
public sealed class SigningCommandTests
{
    [Fact]
    public async Task Sign_head_signs_with_the_key_of_the_operator_only_with_force()
    {
        // Arrange
        using var repository = await OperatorRepository.WithUnsignedHead();

        // Act
        var preview = await repository.Run("signing", "sign-head");
        var review = preview.Output.TrimEnd().Split('\n')[^1].TrimEnd();
        var applied = await repository.Run("signing", "sign-head", "--force", "--review", review.Split(' ')[^1]);
        var repeated = await repository.Run("signing", "sign-head");

        // Assert
        preview.ExitCode.ShouldBe(1, preview.Error);
        preview.Output.ShouldStartWith("preview: Sign ", StringComparison.Ordinal);
        review.ShouldStartWith("review: ", StringComparison.Ordinal);
        applied.ShouldSucceedQuietly();
        repeated.ShouldSucceedQuietly();
        await repository.Git("verify-commit", "HEAD");
        var commits = await repository.Git("rev-list", "--count", "HEAD");
        commits.ShouldBe("2");
    }

    [Fact]
    public async Task Sign_head_signs_the_checkout_of_the_root_option_from_a_directory_outside()
    {
        // Arrange
        using var repository = await OperatorRepository.WithUnsignedHead();

        // Act
        var preview = await repository.RunOutside("signing", "sign-head", "--root", repository.Checkout);
        var review = preview.Output.TrimEnd().Split(' ')[^1];
        var applied = await repository.RunOutside("signing", "sign-head", "--root", repository.Checkout, "--force", "--review", review);

        // Assert
        preview.ExitCode.ShouldBe(1, preview.Error);
        applied.ShouldSucceedQuietly();
        await repository.Git("verify-commit", "HEAD");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Key_commands_start_no_program_of_the_checkout_that_they_run_in()
    {
        // Arrange
        using var repository = await OperatorRepository.WithUnsignedHead();
        var marker = repository.PlantProgram("ssh-keygen");
        repository.PlantProgram("gpg");
        await File.WriteAllTextAsync(repository.At("web-flow.gpg"), "no key\n", TestContext.Current.CancellationToken);

        // Act
        var created = await repository.Run("signing", "create-key", "--path", repository.At("keys/agent"));
        await repository.Run("signing", "import-web-flow-key", "--file", repository.At("web-flow.gpg"));

        // Assert
        created.ShouldSucceedQuietly();
        marker.ShouldNotExistAsFile();
    }

    [Theory]
    [InlineData("sign-head")]
    [InlineData("sign-branch")]
    public async Task Applying_refuses_an_incomplete_review_value(string command)
    {
        // Arrange
        using var repository = await OperatorRepository.WithUnsignedHead();
        var head = await repository.Git("rev-parse", "HEAD");

        // Act
        var run = await repository.Run("signing", command, "--force", "--review", new string('1', 63));

        // Assert
        run.ShouldFail(2, "64 hexadecimal digits");
        var current = await repository.Git("rev-parse", "HEAD");
        current.ShouldBe(head);
    }

    [Fact]
    public async Task Applying_refuses_the_value_of_another_preview()
    {
        // Arrange
        using var repository = await OperatorRepository.WithUnsignedHead();
        var head = await repository.Git("rev-parse", "HEAD");

        // Act
        var run = await repository.Run("signing", "sign-head", "--force", "--review", new string('1', 64));

        // Assert
        run.ShouldFail(2, "Run the preview again and review it.");
        var current = await repository.Git("rev-parse", "HEAD");
        current.ShouldBe(head);
    }

    [Fact]
    public async Task A_key_setting_of_the_repository_is_refused()
    {
        // Arrange
        using var repository = await OperatorRepository.WithUnsignedHead();
        await repository.Git("config", "--local", "gpg.ssh.program", "program");

        // Act
        var run = await repository.Run("signing", "sign-head");

        // Assert
        run.ShouldFail(2, "The configuration of this repository sets gpg.*.program.");
    }

    [Fact]
    public async Task Sign_branch_reports_a_refusal_with_its_own_exit_code()
    {
        // Arrange
        using var repository = await OperatorRepository.WithUnsignedHead();
        var head = await repository.Git("rev-parse", "HEAD");

        // Act
        var run = await repository.Run("signing", "sign-branch", "--base", head, "--force", "--review", new string('1', 64));

        // Assert
        run.ShouldFail(2, "no commits beyond its base");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Create_key_resolves_a_relative_path_and_uses_the_comment()
    {
        // Arrange
        using var directory = CommandLineScenario.InEmptyDirectory();

        // Act
        var run = await directory.Run("signing", "create-key", "--path", "keys/agent", "--comment", "agent@example.invalid");

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain(" agent@example.invalid", StringComparison.Ordinal);
        directory.FileExists("keys/agent").ShouldBeTrue();
        directory.FileExists("keys/agent.pub").ShouldBeTrue();
    }

    [Fact]
    public async Task Verify_key_reads_the_public_list_of_the_account()
    {
        // Arrange
        using var directory = CommandLineScenario.InEmptyDirectory();
        await File.WriteAllTextAsync(Path.Join(directory.WorkingDirectory, "agent.pub"), "ssh-ed25519 AAAAAgentKey\n", TestContext.Current.CancellationToken);
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """[{"key":"ssh-ed25519 AAAAAgentKey"}]""");
        using var client = new HttpClient(handler, disposeHandler: false);

        // Act
        var run = await RepoConfigToolRunner.Capture(["signing", "verify-key", "--account", "octo-agent", "--public-key", "agent.pub"],
            directory.WorkingDirectory, client, TestContext.Current.CancellationToken);

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain("GitHub lists the signing key for octo-agent.", StringComparison.Ordinal);
    }

    [Fact]
    public void Public_data_is_read_without_a_token()
    {
        // Act
        using var client = GitHubConnections.CreateAnonymousClient(RepoConfigCommandLine.UserAgent);

        // Assert
        client.DefaultRequestHeaders.Authorization.ShouldBeNull();
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Import_web_flow_key_refuses_a_file_that_gpg_does_not_recognize()
    {
        // Arrange
        using var repository = await OperatorRepository.WithUnsignedHead();
        var gpg = repository.AddProgram("gpg", "exit 2");
        await File.WriteAllTextAsync(repository.At("web-flow.gpg"), "no key\n", TestContext.Current.CancellationToken);

        // Act
        var run = await repository.Run("signing", "import-web-flow-key", "--file", repository.At("web-flow.gpg"), "--force");

        // Assert
        run.ShouldFail(2, "Nothing was imported.");
        gpg.Arguments().ShouldContain("--show-keys");
        gpg.Environment().ShouldNotContain(static line => line.StartsWith("GH_TOKEN=", StringComparison.Ordinal), "gpg needs no forge token.");
    }

    [Theory]
    [InlineData("sign-tag")]
    [InlineData("sign-head", "--force")]
    [InlineData("sign-head", "--force", "--review", "")]
    [InlineData("sign-branch", "--force")]
    [InlineData("create-key")]
    [InlineData("create-key", "--path", "")]
    [InlineData("verify-key", "--account", "octo-agent")]
    [InlineData("import-web-flow-key", "--force")]
    public async Task An_incomplete_command_line_is_a_parse_error(params string[] arguments)
    {
        // Arrange
        using var directory = CommandLineScenario.InEmptyDirectory();

        // Act
        var run = await directory.Run(["signing", .. arguments]);

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldNotBe(string.Empty);
    }
}
