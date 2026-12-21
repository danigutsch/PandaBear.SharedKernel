using System.Text;
namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Tests <c>verify --base</c>, which compares each label's enc with a base revision read through git.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class BaseRevisionTests
{
    [Fact]
    public async Task Files_whose_labels_and_envelopes_equal_the_base_pass_and_git_is_run_without_a_shell_and_with_its_absolute_path()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        var content = TestRecipients.Yaml([TestRecipients.First, TestRecipients.Second]);
        repository.Write("secrets/a.sops.yaml", content);
        var runner = ToolScripts.Git(new Dictionary<string, string> { ["secrets/a.sops.yaml"] = content });

        // Act
        var run = await repository.Run(runner, "verify", "--base", "origin/main");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldNotContain("changed: needs review", StringComparison.Ordinal);
        runner.Requests.Select(static r => r.Executable).Distinct().ToArray().ShouldBe(["/fake/git"]);
        runner.Requests.Select(static r => string.Join(' ', r.Arguments)).ShouldContain($"-C {Path.GetFullPath(repository.Root)} rev-parse --verify --quiet origin/main^{{commit}}");
        var show = runner.Requests.Where(static r => r.Arguments.Contains("show")).ToArray().ShouldHaveSingleItem();
        show.Arguments.ShouldBe(["-C", Path.GetFullPath(repository.Root), "show", "origin/main:./secrets/a.sops.yaml"]);
    }

    [Fact]
    public async Task A_label_whose_envelope_is_new_or_different_needs_review_and_fails_unless_allowed_by_name()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        var current = TestRecipients.Yaml([TestRecipients.First, TestRecipients.Second]);
        repository.Write("secrets/a.sops.yaml", current);
        var runner = ToolScripts.Git(new Dictionary<string, string> { ["secrets/a.sops.yaml"] = TestRecipients.Yaml([TestRecipients.First, TestRecipients.Third]) });

        // Act
        var strict = await repository.Run(runner, "verify", "--base", "HEAD~1");
        var allowed = await repository.Run(runner, "verify", "--base", "HEAD~1", "--allow-changed-recipients");

        // Assert
        strict.ExitCode.ShouldBe(1);
        strict.Output.ShouldContain($"secrets/a.sops.yaml: changed: needs review: recipient {TestRecipients.Second} is new", StringComparison.Ordinal);
        allowed.ShouldSucceed();
        allowed.Output.ShouldContain("changed: needs review", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_label_whose_enc_differs_from_the_base_is_reported_as_changed()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write("secrets/a.sops.yaml", TestRecipients.Yaml([TestRecipients.First, TestRecipients.Second]));
        var runner = ToolScripts.Git(new Dictionary<string, string> { ["secrets/a.sops.yaml"] = ToolScripts.Rotated(TestRecipients.First) });

        // Act
        var run = await repository.Run(runner, "verify", "--base", "main");

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldContain($"recipient {TestRecipients.First} has a different enc", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_is_new_since_the_base_or_unreadable_there_has_every_label_changed()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write("secrets/new.sops.yaml", TestRecipients.Yaml([TestRecipients.First, TestRecipients.Second]));
        repository.Write("secrets/garbled.sops.yaml", TestRecipients.Yaml([TestRecipients.First, TestRecipients.Second]));
        var runner = ToolScripts.Git(new Dictionary<string, string> { ["secrets/garbled.sops.yaml"] = "not: sops" });

        // Act
        var run = await repository.Run(runner, "verify", "--base", "main");

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldContain($"secrets/new.sops.yaml: changed: needs review: recipient {TestRecipients.First} is new", StringComparison.Ordinal);
        run.Output.ShouldContain($"secrets/garbled.sops.yaml: changed: needs review: recipient {TestRecipients.First} is new", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("-x")]
    [InlineData("--output=/tmp/x")]
    [InlineData("a:b")]
    [InlineData("a b")]
    [InlineData("a\nb")]
    [InlineData("")]
    public async Task A_revision_that_could_be_an_option_or_a_path_is_refused_before_git_runs(string revision)
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write("secrets/a.sops.yaml", TestRecipients.Yaml([TestRecipients.First, TestRecipients.Second]));
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await repository.Run(runner, "verify", "--base", revision);

        // Assert
        run.ExitCode.ShouldBe(2);
        runner.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_git_an_unknown_revision_or_a_failing_show_is_a_failure_not_a_pass()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write("secrets/a.sops.yaml", TestRecipients.Yaml([TestRecipients.First, TestRecipients.Second]));

        // Act
        var noGit = await repository.RunWithoutPrograms("verify", "--base", "main");
        var unknown = await repository.Run(ToolScripts.Git([], revParseExit: 1), "verify", "--base", "nope");
        var failingShow = await repository.Run(new ScriptedToolRunner(request => request.Arguments.Contains("show") ? ScriptedToolRunner.Result(128, string.Empty, "fatal") : ScriptedToolRunner.Result(0, request.Arguments.Contains("ls-tree") ? "100644 blob abc\tsecrets/a.sops.yaml\0" : "x")), "verify", "--base", "main");

        // Assert
        noGit.ShouldFail(2, "git was not found on PATH.");
        unknown.ExitCode.ShouldBe(2);
        failingShow.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task Without_base_no_git_is_run_and_the_allow_flag_alone_is_harmless()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write("secrets/a.sops.yaml", TestRecipients.Yaml([TestRecipients.First, TestRecipients.Second]));
        var runner = ScriptedToolRunner.Unused();

        // Act
        var run = await repository.Run(runner, "verify", "--allow-changed-recipients");

        // Assert
        run.ShouldSucceed();
        runner.Requests.ShouldBeEmpty();
        Encoding.UTF8.GetByteCount(run.Output).ShouldBeGreaterThan(0);
    }
}
