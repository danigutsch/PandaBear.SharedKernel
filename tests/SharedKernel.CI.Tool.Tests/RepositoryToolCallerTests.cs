using System.CommandLine;
using SharedKernel.CI.Tool.Tests.Conventions;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Guards that the CI tool command lines in workflows and the tool README parse against the real command tree.</summary>
[TestScope(TestScope.Component)]
public sealed class RepositoryToolCallerTests
{
    [Fact]
    public void Every_repository_tool_command_line_in_workflows_and_the_tool_readme_parses()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var command = RepositoryToolInvocation.CreateCommand(root);

        // Act
        var failures = RepositoryToolCallers.Find(root)
            .Select(caller => (Caller: caller, Result: command.Parse(caller.Arguments)))
            .Where(static parsed => parsed.Result.Errors.Count > 0 || parsed.Result.CommandResult.Command is RootCommand)
            .Select(static parsed => parsed.Caller.File + ": " + string.Join(' ', parsed.Caller.Arguments) + " => "
                + string.Join("; ", parsed.Result.Errors.Select(static error => error.Message)))
            .ToArray();

        // Assert
        failures.ShouldBeEmpty();
    }

    [Fact]
    public void Ci_selection_passes_the_base_revision_on_one_command_line()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();

        // Act
        var selections = RepositoryToolCallers.Find(root)
            .Where(static caller => caller.File == ".github/workflows/ci-selection-reusable.yml" && caller.Arguments is ["select", ..])
            .Select(static caller => string.Join(' ', caller.Arguments))
            .ToArray();

        // Assert
        selections.ShouldNotBeEmpty();
        selections.ShouldAllSatisfy(static selection =>
            selection.ShouldStartWith("select --base $BASE_SHA --github-output $GITHUB_OUTPUT", "An empty base selects every test project with a reason."));
    }

    [Fact]
    public void Tool_readme_runs_the_installed_tool_and_the_project()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();

        // Act
        var readmeCallers = RepositoryToolCallers.Find(root)
            .Where(static caller => caller.File == "tools/SharedKernel.CI.Tool/README.md")
            .Select(static caller => string.Join(' ', caller.Arguments))
            .ToArray();

        // Assert
        readmeCallers.ShouldBe(
            [
                "verify-commit-message --file <commit-message-file>",
                "select --base <object-id>",
                "verify-format",
                "run --slice library",
                "openapi refresh --target library",
                "install-playwright --project <test-project> --browser chromium --with-dependencies",
                "stage-candidate --pin <candidate.json> --library-root . --output <feed> --repository danigutsch/PandaBear.SharedKernel --forge github",
                "prune-prereleases --repository danigutsch/PandaBear.SharedKernel --forge github --keep 3",
                "verify-commit-message --event <event.json>",
                "run-mutation-tests",
                "run --slice library --coverage --install-playwright --playwright-dependencies --github-summary $GITHUB_STEP_SUMMARY",
                "run --slice library --shard <index>/<count>",
                "local-check --base origin/main",
                "local-check --base origin/main --strict -- --filter-not-trait Category=Slow",
                "coverage measure-staged --report TestResults/selection",
                "coverage record-symbols",
                "coverage verify --report artifacts --base $BASE_SHA --symbols TestResults/symbol-evidence.json",
                "run --slice library --coverage --coverage-evidence",
                "coverage measure-staged --evidence TestResults/selection/execution-library/results/coverage-evidence.json",
                "coverage verify --report artifacts --base $BASE_SHA --symbols TestResults/symbol-evidence.json --details"
                    + " --details-output TestResults/coverage-details.json",
                "coverage record-symbols",
                "coverage verify --whole-repository --report TestResults/whole --symbols TestResults/symbol-evidence.json"
                    + " --output TestResults/whole-gate.json --details-output TestResults/whole-details.json",
                "stage-candidate --pin .config/sharedkernel-candidate.json --library-root <sharedkernel-checkout> --output .local/sharedkernel-feed"
                    + " --repository danigutsch/PandaBear.SharedKernel --forge github",
                "stage-candidate --pin .config/sharedkernel-candidate.json --library-root <sharedkernel-checkout> --output .local/sharedkernel-feed"
                    + " --feed <packages>",
                "stage-candidate --pin .config/sharedkernel-candidate.json --output .local/sharedkernel-feed --repository danigutsch/PandaBear.SharedKernel --forge github",
                "stage-candidate --pin .config/sharedkernel-candidate.json --output .local/sharedkernel-feed --feed <packages>",
                "stage-candidate --pin .config/sharedkernel-candidate.json --pin .config/ai-candidate.json --output .local/sharedkernel-feed --forge github",
                "adopt-candidate --version 1.0.0-alpha.1.1 --repository danigutsch/PandaBear.SharedKernel --forge github --output .local/sharedkernel-feed",
                "adopt-candidate --version 1.0.0-alpha.1.1 --repository danigutsch/PandaBear.SharedKernel --forge github --output .local/sharedkernel-feed --force",
                "install-candidate-tools --output .local/sharedkernel-feed --repository danigutsch/PandaBear.SharedKernel --forge github",
                "install-candidate-tools --output .local/sharedkernel-feed --repository danigutsch/PandaBear.SharedKernel --forge github --force",
                "install-candidate-tools --output .local/sharedkernel-feed --feed <packages> --tool PandaBear.SharedKernel.CI.Tool --tool-path <directory> --force",
                "pack-candidate-archive --candidate <candidate-directory>",
                "pack-tool-assets --input <directory> --output <directory> --version <package-version> --revision <sha> --platform linux-x64",
                "verify-tool-assets --manifest tool-assets.json --archive tool-assets-linux-x64.tar --sha256 <hash>",
                "prune-prereleases --repository danigutsch/PandaBear.SharedKernel --forge github --keep 3 --protect 0.1.0-alpha.530.1",
                "prune-prereleases --repository danigutsch/PandaBear.SharedKernel --forge github --keep 3 --protect 0.1.0-alpha.530.1 --force",
                "rerun-cancelled-run --repository danigutsch/PandaBear.SharedKernel --run 12345678901",
                "rerun-pull-request-runs --repository danigutsch/PandaBear.SharedKernel --sha 0123456789abcdef0123456789abcdef01234567"
                    + " --workflow PR Metadata --workflow SharedKernel validation",
                "find-green-tree --forge https://codeberg.org --repository owner/name --event push --sha 0123456789abcdef0123456789abcdef01234567"
                    + " --context-prefix check / test ( --github-output $GITHUB_OUTPUT",
                "verify-restore-warnings --log restore.log --report restore-warnings.json",
                "warning-summary --report restore-warnings.json --report lint-warnings.json --summary $GITHUB_STEP_SUMMARY",
                "warning-report --tool Markdown lint --outcome $MARKDOWN_OUTCOME --report markdown-warnings.json",
                "verify-commit-message --file $1",
                "plan-mutation-tests",
                "record-test-durations --evidence <directory>",
                "verify-mutation-score --reports TestResults/mutation-reports",
                "run-mutation-tests",
            ],
            "Installation and the commit-msg hook run the installed ci tool, and this repository runs the project.");
    }

    [Theory]
    [InlineData(".github/workflows/ci-selection-reusable.yml", "select")]
    [InlineData(".github/workflows/ci-reusable.yml", "run")]
    [InlineData(".github/workflows/ci-reusable.yml", "record-symbols")]
    [InlineData(".github/workflows/ci-reusable.yml", "verify")]
    [InlineData(".github/workflows/ci-rerun-reusable.yml", "rerun-pull-request-runs")]
    [InlineData(".github/workflows/ci.yml", "stage-candidate")]
    [InlineData(".github/workflows/pr-metadata-reusable.yml", "verify-commit-message")]
    [InlineData(".github/workflows/prune-prereleases.yml", "prune-prereleases")]
    [InlineData(".github/workflows/rerun-cancelled-reusable.yml", "rerun-cancelled-run")]
    [InlineData("tools/SharedKernel.CI.Tool/README.md", "select")]
    [InlineData("tools/SharedKernel.CI.Tool/README.md", "run")]
    [InlineData("tools/SharedKernel.CI.Tool/README.md", "refresh")]
    [InlineData("tools/SharedKernel.CI.Tool/README.md", "install-playwright")]
    [InlineData("tools/SharedKernel.CI.Tool/README.md", "stage-candidate")]
    [InlineData("tools/SharedKernel.CI.Tool/README.md", "pack-candidate-archive")]
    [InlineData("tools/SharedKernel.CI.Tool/README.md", "prune-prereleases")]
    [InlineData("tools/SharedKernel.CI.Tool/README.md", "rerun-pull-request-runs")]
    [InlineData("tools/SharedKernel.CI.Tool/README.md", "verify-commit-message")]
    [InlineData("tools/SharedKernel.CI.Tool/README.md", "run-mutation-tests")]
    public void Callers_invoke_the_repository_tool_command(string file, string commandName)
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var command = RepositoryToolInvocation.CreateCommand(root);

        // Act
        var commandNames = RepositoryToolCallers.Find(root)
            .Where(caller => caller.File == file)
            .Select(caller => command.Parse(caller.Arguments).CommandResult.Command.Name)
            .ToArray();

        // Assert
        commandNames.ShouldContain(commandName);
    }
}
