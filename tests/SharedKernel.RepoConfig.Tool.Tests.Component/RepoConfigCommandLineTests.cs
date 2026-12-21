namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Checks the repo-config tool's command-line surface: help text, parse errors, the root option and documented command lines.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
public sealed class RepoConfigCommandLineTests
{
    [Fact]
    public async Task Root_help_lists_every_command()
    {
        // Arrange
        using var commandLine = CommandLineScenario.OutsideRepository();

        // Act
        var run = await commandLine.Run("--help");

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain("  init ", StringComparison.Ordinal);
        run.Output.ShouldContain("  verify ", StringComparison.Ordinal);
        run.Output.ShouldContain("  diff ", StringComparison.Ordinal);
        run.Output.ShouldContain("  set <key> <value> ", StringComparison.Ordinal);
        run.Output.ShouldContain("  get <query> ", StringComparison.Ordinal);
        run.Output.ShouldContain("  github ", StringComparison.Ordinal);
        run.Output.ShouldContain("  automation ", StringComparison.Ordinal);
        run.Output.ShouldContain("  verify-text-encoding ", StringComparison.Ordinal);
        run.Output.ShouldContain("  verify-podman-dns ", StringComparison.Ordinal);
        run.Output.ShouldContain("  verify-json ", StringComparison.Ordinal);
        run.Output.ShouldContain("  verify-line-endings ", StringComparison.Ordinal);
        run.Output.ShouldContain("  verify-links ", StringComparison.Ordinal);
        run.Output.ShouldContain("  verify-gherkin ", StringComparison.Ordinal);
        run.Output.ShouldContain("  verify-action-pins ", StringComparison.Ordinal);
        run.Output.ShouldContain("  verify-target-frameworks ", StringComparison.Ordinal);
        run.Output.ShouldContain("  verify-msbuild-overrides ", StringComparison.Ordinal);
        run.Output.ShouldContain("  verify-analyzer-policy ", StringComparison.Ordinal);
        run.Output.ShouldContain("  security ", StringComparison.Ordinal);
        run.Output.ShouldContain("  dependency ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_command_is_a_parse_error()
    {
        // Arrange
        using var commandLine = CommandLineScenario.OutsideRepository();

        // Act
        var run = await commandLine.Run();

        // Assert
        run.ShouldFail(1, "Required command was not provided.");
    }

    [Fact]
    public async Task Version_option_writes_the_version_to_standard_output()
    {
        // Arrange
        using var commandLine = CommandLineScenario.OutsideRepository();

        // Act
        var run = await commandLine.Run("--version");

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.Trim().ShouldNotBe(string.Empty);
    }

    [Theory]
    [InlineData("github")]
    [InlineData("automation")]
    [InlineData("security")]
    [InlineData("dependency")]
    public async Task Command_groups_require_a_subcommand(string group)
    {
        // Arrange
        using var directory = CommandLineScenario.InEmptyDirectory();

        // Act
        var run = await directory.Run(group);

        // Assert
        run.ShouldFail(1, "Required command was not provided.");
    }

    [Fact]
    public async Task Root_option_defaults_to_the_working_directory()
    {
        // Arrange
        using var directory = CommandLineScenario.InEmptyDirectory();

        // Act
        var run = await directory.Run("init");

        // Assert
        run.ShouldSucceedQuietly();
        directory.FileExists("roadmap/config.json").ShouldBeTrue();
    }

    [Fact]
    public async Task Root_option_resolves_relative_paths_against_the_working_directory()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        var workingDirectory = Path.GetDirectoryName(workspace.RootPath).ShouldNotBeNull();
        var relativeRoot = Path.GetFileName(workspace.RootPath);
        using var commandLine = CommandLineScenario.In(workingDirectory);

        // Act
        var run = await commandLine.Run("init", "--root", relativeRoot);

        // Assert
        run.ShouldSucceedQuietly();
        workspace.FileExists("roadmap/config.json").ShouldBeTrue();
    }

    [Fact]
    public async Task Dot_root_verifies_the_working_directory()
    {
        // Arrange
        using var directory = CommandLineScenario.InEmptyDirectory();
        var initRun = await directory.Run("init", "--root", ".");
        initRun.ShouldSucceed();

        // Act
        var verifyRun = await directory.Run("verify", "--root", ".");
        var diffRun = await directory.Run("diff", "--root", ".");

        // Assert
        verifyRun.ShouldSucceedQuietly();
        verifyRun.Output.ShouldContain("Repository config is valid.", StringComparison.Ordinal);
        diffRun.ShouldSucceedQuietly();
        diffRun.Output.ShouldContain("Repository config has no drift.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("github sync", "sync")]
    [InlineData("github sync --force --root .", "sync")]
    [InlineData("github reconcile --root .", "reconcile")]
    [InlineData("github reconcile --force --root .", "reconcile")]
    [InlineData("github import --root .", "import")]
    [InlineData("github import --force --root .", "import")]
    [InlineData("verify-text-encoding --root .", "verify-text-encoding")]
    [InlineData("verify-podman-dns", "verify-podman-dns")]
    [InlineData("verify-podman-dns --verbosity q", "verify-podman-dns")]
    [InlineData("get next-unblocked --type issue", "get")]
    [InlineData("get blockers-of RM-004", "get")]
    [InlineData("get by-label \"area: tooling\" --limit 3", "get")]
    [InlineData("set github.repository owner/repository --root .", "set")]
    [InlineData("automation plan-github --root .", "plan-github")]
    [InlineData("automation publish-result --root .", "publish-result")]
    [InlineData("automation publish-result --force --root .", "publish-result")]
    [InlineData("verify-json", "verify-json")]
    [InlineData("verify-json --root .", "verify-json")]
    [InlineData("verify-line-endings --root .", "verify-line-endings")]
    [InlineData("verify-links", "verify-links")]
    [InlineData("verify-links roadmap/README.md docs --root .", "verify-links")]
    [InlineData("verify-action-pins", "verify-action-pins")]
    [InlineData("verify-action-pins --manifest .github/action-pins.json --root .", "verify-action-pins")]
    [InlineData("verify-target-frameworks", "verify-target-frameworks")]
    [InlineData("verify-target-frameworks --root .", "verify-target-frameworks")]
    [InlineData("verify-msbuild-overrides", "verify-msbuild-overrides")]
    [InlineData("verify-msbuild-overrides --root .", "verify-msbuild-overrides")]
    [InlineData("verify-analyzer-policy", "verify-analyzer-policy")]
    [InlineData("verify-analyzer-policy --root .", "verify-analyzer-policy")]
    [InlineData("verify-gherkin", "verify-gherkin")]
    [InlineData("verify-gherkin tests/Features tests/a.feature --root .", "verify-gherkin")]
    [InlineData("dependency submit --snapshot TestResults/dependency-snapshot.json --repository owner/repository", "submit")]
    [InlineData("dependency submit --snapshot snapshot.json --repository owner/repository --force --root .", "submit")]
    [InlineData("dependency verify-license-exceptions", "verify-license-exceptions")]
    [InlineData("dependency verify-license-exceptions --github-output \"$GITHUB_OUTPUT\" --root .", "verify-license-exceptions")]
    public void Command_lines_parse_to_their_command(string commandLine, string expectedCommand)
    {
        // Arrange
        var rootCommand = RepoConfigCommandLine.Create(new RepoConfigToolEnvironment(Path.GetTempPath()));
        var args = DocumentedCommandLines.Arguments(commandLine);

        // Act
        var parseResult = rootCommand.Parse(args);

        // Assert
        parseResult.Errors.ShouldBeEmpty();
        parseResult.CommandResult.Command.Name.ShouldBe(expectedCommand);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task Blank_root_option_is_a_parse_error(string root)
    {
        // Arrange
        using var directory = CommandLineScenario.InEmptyDirectory();

        // Act
        var run = await directory.Run("init", "--root", root);

        // Assert
        run.ShouldFail(1, "--root requires a directory path.");
        directory.FileExists("roadmap/config.json").ShouldBeFalse();
    }

    [Fact]
    public async Task Root_option_with_a_null_character_from_a_response_file_is_a_parse_error()
    {
        // Arrange
        using var directory = CommandLineScenario.InEmptyDirectory();
        var responseFilePath = Path.Combine(directory.WorkingDirectory, "arguments.rsp");
        await File.WriteAllLinesAsync(responseFilePath, ["init", "--root", "a\0b"], TestContext.Current.CancellationToken);

        // Act
        var run = await directory.Run("@" + responseFilePath);

        // Assert
        run.ShouldFail(1, "--root path contains a null character.");
        directory.FileExists("roadmap/config.json").ShouldBeFalse();
    }

    [Fact]
    public async Task Root_option_without_a_value_is_a_parse_error()
    {
        // Arrange
        using var directory = CommandLineScenario.InEmptyDirectory();

        // Act
        var run = await directory.Run("init", "--root");

        // Assert
        run.ShouldFail(1, "Required argument missing for option: '--root'.");
        directory.FileExists("roadmap/config.json").ShouldBeFalse();
    }

    [Theory]
    [InlineData("verify")]
    [InlineData("verify-json")]
    [InlineData("baseline", "verify")]
    public async Task A_root_that_is_not_a_directory_is_an_error(params string[] command)
    {
        // Arrange
        using var directory = CommandLineScenario.InEmptyDirectory();

        // Act
        var run = await directory.Run([.. command, "--root", "missing"]);

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldBe("repo: --root is not an existing directory: " + Path.Combine(directory.WorkingDirectory, "missing") + "\n");
    }

    [Fact]
    public async Task Init_creates_a_root_that_does_not_exist_yet()
    {
        // Arrange
        using var directory = CommandLineScenario.InEmptyDirectory();

        // Act
        var run = await directory.Run("init", "--root", "new");

        // Assert
        run.ShouldSucceedQuietly();
        directory.FileExists("new/roadmap/config.json").ShouldBeTrue();
    }

    [Theory]
    [InlineData("sync")]
    [InlineData("reconcile")]
    [InlineData("import")]
    public async Task GitHub_command_help_describes_force_and_root(string command)
    {
        // Arrange
        using var commandLine = CommandLineScenario.OutsideRepository();

        // Act
        var run = await commandLine.Run("github", command, "--help");

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain("--force", StringComparison.Ordinal);
        run.Output.ShouldContain("--root <path>", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Publish_result_help_describes_force_and_root()
    {
        // Arrange
        using var commandLine = CommandLineScenario.OutsideRepository();

        // Act
        var run = await commandLine.Run("automation", "publish-result", "--help");

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain("Previews", StringComparison.Ordinal);
        run.Output.ShouldContain("--force", StringComparison.Ordinal);
        run.Output.ShouldContain("--root <path>", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_help_lists_every_query()
    {
        // Arrange
        using var commandLine = CommandLineScenario.OutsideRepository();

        // Act
        var run = await commandLine.Run("get", "--help");

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain("next-priority", StringComparison.Ordinal);
        run.Output.ShouldContain("next-unblocked", StringComparison.Ordinal);
        run.Output.ShouldContain("next-work", StringComparison.Ordinal);
        run.Output.ShouldContain("next-blockers", StringComparison.Ordinal);
        run.Output.ShouldContain("next-enablers", StringComparison.Ordinal);
        run.Output.ShouldContain("low-hanging-fruit", StringComparison.Ordinal);
        run.Output.ShouldContain("pareto", StringComparison.Ordinal);
        run.Output.ShouldContain("blocking-overview", StringComparison.Ordinal);
        run.Output.ShouldContain("tags", StringComparison.Ordinal);
        run.Output.ShouldContain("labels", StringComparison.Ordinal);
        run.Output.ShouldContain("blockers-of", StringComparison.Ordinal);
        run.Output.ShouldContain("by-tag", StringComparison.Ordinal);
        run.Output.ShouldContain("by-label", StringComparison.Ordinal);
        run.Output.ShouldContain("--limit <limit>", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_rejects_an_unknown_query_before_loading_the_roadmap()
    {
        // Arrange
        using var directory = CommandLineScenario.InEmptyDirectory();

        // Act
        var run = await directory.Run("get", "bogus");

        // Assert
        run.ShouldFail(1, "Argument 'bogus' not recognized.");
        run.Error.ShouldNotContain("repo:", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("blockers-of", null, "get blockers-of requires an item ID.")]
    [InlineData("by-tag", null, "get by-tag requires a tag.")]
    [InlineData("by-label", null, "get by-label requires a label.")]
    [InlineData("next-work", "RM-001", "get next-work does not take a value; found 'RM-001'.")]
    [InlineData("tags", "enabler", "get tags does not take a value; found 'enabler'.")]
    public async Task Get_validates_the_query_value_before_loading_the_roadmap(string query, string? value, string expectedError)
    {
        // Arrange
        using var directory = CommandLineScenario.InEmptyDirectory();
        string[] args = value is null ? ["get", query] : ["get", query, value];

        // Act
        var run = await directory.Run(args);

        // Assert
        run.ShouldFail(1, expectedError);
        run.Error.ShouldNotContain("repo:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Set_help_lists_the_supported_key()
    {
        // Arrange
        using var commandLine = CommandLineScenario.OutsideRepository();

        // Act
        var run = await commandLine.Run("set", "--help");

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain("github.repository", StringComparison.Ordinal);
    }

    [Fact]
    public void Documented_command_lines_parse_without_errors()
    {
        // Arrange
        var commandLines = DocumentedCommandLines.Find(DocumentedCommandLines.ReadToolReadme())
            .Concat(DocumentedCommandLines.Find(RoadmapTemplates.RoadmapReadme))
            .ToArray();
        var rootCommand = RepoConfigCommandLine.Create(new RepoConfigToolEnvironment(Path.GetTempPath()));

        // Act
        var parseErrors = commandLines
            .SelectMany(commandLine => rootCommand
                .Parse(DocumentedCommandLines.Arguments(commandLine))
                .Errors
                .Select(parseError => $"{commandLine}: {parseError.Message}"))
            .ToArray();

        // Assert
        commandLines.ShouldNotBeEmpty();
        parseErrors.ShouldBeEmpty();
    }

    [Fact]
    public async Task Diagram_directive_parses_a_valid_command_line_without_running_it()
    {
        // Arrange
        using var repository = RepoConfigScenario.Uninitialized();

        // Act
        var run = await repository.Run("[diagram]", "init");

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain("[ init [ --root <", StringComparison.Ordinal);
        repository.Workspace.FileExists("roadmap/config.json").ShouldBeFalse("The directive prints the parse diagram instead of running init.");
    }

    [Fact]
    public async Task Diagram_directive_fails_a_misspelled_option_without_running_the_command()
    {
        // Arrange
        using var directory = CommandLineScenario.InEmptyDirectory();

        // Act
        var run = await directory.Run("[diagram]", "init", "--rot", directory.WorkingDirectory);

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldContain("--rot", StringComparison.Ordinal);
        directory.FileExists("roadmap/config.json").ShouldBeFalse("A diagram never runs the command, even when parsing fails.");
    }
}
