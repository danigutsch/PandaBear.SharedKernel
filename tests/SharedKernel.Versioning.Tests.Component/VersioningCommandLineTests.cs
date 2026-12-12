namespace SharedKernel.Versioning.Tests.Component;

/// <summary>
/// Tests parsing, help output, dispatch, and error handling of the versioning command line, and that documented command lines still parse.
/// </summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.VersioningCapability)]
public static class VersioningCommandLineTests
{
    private static readonly string[] CommandNames =
    [
        "classify-commit",
        "compute",
        "calculate",
        "check-public-api-baselines",
        "validate-package-metadata",
        "has-breaking-change-marker",
        "check-api-compatibility",
        "pack",
        "pack-dev",
        "prepare-release",
        "verify-lock-coverage",
        "create-candidate",
        "compare-candidates",
        "compare-candidate-dependencies",
        "verify-candidate-source-link",
        "validate-candidate",
        "consume-candidate",
        "consume-packages",
        "merge-evidence",
        "verify-consumer",
    ];

    [Fact]
    public static async Task Root_help_lists_every_command_on_standard_output()
    {
        // Act
        var result = await VersioningCommandLineRunner.Invoke(["--help"], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Error.ShouldBe(string.Empty);
        result.Output.ShouldContain("Usage:", StringComparison.Ordinal);
        foreach (var command in CommandNames)
        {
            result.Output.ShouldContain("  " + command + " ", StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("classify-commit", "<message>...")]
    [InlineData("compute", "--base <version> (REQUIRED)", "--prerelease <label>", "--sha <sha>")]
    [InlineData("calculate", "--version-kind <prerelease|stable>", "--run-number <number>", "--sha <sha>", "--github-output <path>", "--github-summary <path>", "--repo-root <path>")]
    [InlineData("check-public-api-baselines", "--repo-root <path>")]
    [InlineData("validate-package-metadata", "--repo-root <path>")]
    [InlineData("has-breaking-change-marker", "<git-range>", "--repo-root <path>")]
    [InlineData("check-api-compatibility", "--version <version>", "--release-phase <alpha|beta|rc|stable>", "--baseline-version <version>", "--breaking-marker", "--output-root <path>", "--repo-root <path>")]
    [InlineData("pack", "--version <version>", "--assembly-version <version>", "--file-version <version>", "--informational-version <version>", "--output-root <path>", "--skip-restore-check", "--repo-root <path>")]
    [InlineData("pack-dev", "<project>", "--feed <path> (REQUIRED)", "--version <version>", "--repo-root <path>")]
    [InlineData("prepare-release", "--version <version> (REQUIRED)", "--package-dir <path> (REQUIRED)", "--output-dir <path>", "--source-tag <tag>", "--release-impact <impact>", "--sha <sha>", "--repo-root <path>")]
    [InlineData("verify-lock-coverage", "--repo-root <path>")]
    [InlineData("create-candidate", "--version <version>", "--baseline-version <version>", "--repo-root <path>", "--record-symbols")]
    [InlineData("compare-candidates", "--baseline <path> (REQUIRED)", "--candidate <path> (REQUIRED)", "--apicompat <path> (REQUIRED)", "--output <path> (REQUIRED)")]
    [InlineData("compare-candidate-dependencies", "--baseline <path> (REQUIRED)", "--candidate <path> (REQUIRED)", "--output <path> (REQUIRED)")]
    [InlineData("verify-candidate-source-link", "--candidate <path> (REQUIRED)", "--symbols <path> (REQUIRED)",
        "--source-url-pattern <url> (REQUIRED)", "--tool-package <id>", "--output <path> (REQUIRED)")]
    [InlineData("validate-candidate", "--version <version>", "--baseline-version <version>", "--aot", "--repo-root <path>")]
    [InlineData("consume-candidate", "--candidate <path>", "--candidate-directory <path>", "--output <path>", "--aot", "--repo-root <path>")]
    [InlineData("consume-packages", "--feed <path> (REQUIRED)", "--version <version> (REQUIRED)", "--aot", "--repo-root <path>")]
    [InlineData("verify-consumer", "<command>...", "--candidate <file> (REQUIRED)", "--solution <file>", "--output <file>", "--recipe <file>", "--recipe-input <name=value>", "--repo-root <path>")]
    public static async Task Command_help_lists_arguments_and_options_on_standard_output(string command, params string[] expected)
    {
        // Act
        var result = await VersioningCommandLineRunner.Invoke([command, "--help"], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Error.ShouldBe(string.Empty);
        result.Output.ShouldContain(" " + command, StringComparison.Ordinal);
        result.Output.ShouldContainInOrder(expected);
    }

    [Fact]
    public static async Task Version_option_prints_the_version_on_standard_output()
    {
        // Act
        var result = await VersioningCommandLineRunner.Invoke(["--version"], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Error.ShouldBe(string.Empty);
        result.Output.Trim().ShouldNotBe(string.Empty);
    }

    [Fact]
    public static async Task Missing_command_is_a_parse_error()
    {
        // Act
        var result = await VersioningCommandLineRunner.Invoke([], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("Required command was not provided.", StringComparison.Ordinal);
        result.Output.ShouldContain("Usage:", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Unrecognized command or argument 'unknown'.", "unknown")]
    [InlineData("Unrecognized command or argument '--unknown'.", "check-public-api-baselines", "--unknown", "value")]
    [InlineData("Required argument missing for option: '--version'.", "check-api-compatibility", "--version")]
    [InlineData("Required argument 'message' missing for command: 'classify-commit'.", "classify-commit")]
    [InlineData("Required argument 'git-range' missing for command: 'has-breaking-change-marker'.", "has-breaking-change-marker")]
    [InlineData("Option '--base' is required.", "compute")]
    [InlineData("Option '--version' is required.", "prepare-release", "--package-dir", "packages")]
    [InlineData("Option '--package-dir' is required.", "prepare-release", "--version", "1.2.3")]
    [InlineData("Option '--feed' is required.", "consume-packages", "--version", "1.2.3")]
    [InlineData("Argument 'beta' not recognized.", "calculate", "--version-kind", "beta")]
    [InlineData("Argument 'production' not recognized.", "calculate", "--version-kind", "production")]
    [InlineData("Option '--run-number' is required when '--version-kind' is prerelease.", "calculate")]
    [InlineData("Argument 'gamma' not recognized.", "check-api-compatibility", "--release-phase", "gamma")]
    [InlineData("Option '--base' expects a semantic version, but got 'not-a-version'.", "compute", "--base", "not-a-version")]
    [InlineData("Option '--version' expects a semantic version, but got '1.2'.", "create-candidate", "--version", "1.2")]
    [InlineData("Option '--baseline-version' expects a semantic version, but got 'latest'.", "validate-candidate", "--baseline-version", "latest")]
    [InlineData("Option '--version' expects a semantic version, but got 'v1'.", "consume-packages", "--feed", "packages", "--version", "v1")]
    [InlineData("Option '--candidate' or '--candidate-directory' is required.", "consume-candidate")]
    [InlineData("Options '--candidate' and '--candidate-directory' cannot be combined.", "consume-candidate", "--candidate", "candidate.json", "--candidate-directory", "candidates")]
    [InlineData("Option '--candidate' is required.", "verify-consumer", "--", "dotnet", "test")]
    [InlineData("Required argument 'command' missing for command: 'verify-consumer'.", "verify-consumer", "--candidate", "candidate.json")]
    [InlineData("Option '--recipe' cannot be combined with a command.", "verify-consumer", "--candidate", "candidate.json", "--recipe", "steps.json", "--", "dotnet", "test")]
    [InlineData("Option '--recipe-input' requires '--recipe'.", "verify-consumer", "--candidate", "candidate.json", "--recipe-input", "input=value", "--", "dotnet", "test")]
    public static async Task Invalid_command_lines_are_parse_errors_on_standard_error(string expectedError, params string[] args)
    {
        // Act
        var result = await VersioningCommandLineRunner.Invoke(args, TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain(expectedError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("classify-commit", "classify-commit", "feat(api)!:", "remove", "route")]
    [InlineData("compute", "compute", "--base", "0.1.0", "--prerelease", "alpha.1", "--sha", "abc123")]
    [InlineData("calculate", "calculate", "--repo-root", "/repo", "--version-kind", "stable", "--run-number", "42.1", "--sha", "abc123", "--github-output", "output.txt", "--github-summary", "summary.md")]
    [InlineData("check-public-api-baselines", "check-public-api-baselines", "--repo-root", "/repo")]
    [InlineData("validate-package-metadata", "validate-package-metadata", "--repo-root", "/repo")]
    [InlineData("has-breaking-change-marker", "has-breaking-change-marker", "origin/main..HEAD", "--repo-root", "/repo")]
    [InlineData("check-api-compatibility", "check-api-compatibility", "--version", "1.2.3", "--release-phase", "stable", "--baseline-version", "1.2.2", "--breaking-marker", "--output-root", "artifacts/api", "--repo-root", "/repo")]
    [InlineData("pack", "pack", "--version", "1.2.3", "--assembly-version", "1.0.0.0", "--file-version", "1.2.3.0", "--informational-version", "1.2.3+sha.abc123", "--output-root", "artifacts", "--repo-root", "/repo", "--skip-restore-check")]
    [InlineData("pack-dev", "pack-dev", "--feed", "feed", "--version", "0.1.0-dev.local", "--repo-root", "/repo", "SharedKernel.Results", "SharedKernel.Domain")]
    [InlineData("prepare-release", "prepare-release", "--version", "1.2.3", "--package-dir", "packages", "--output-dir", "release", "--repo-root", "/repo", "--source-tag", "v1.2.2", "--release-impact", "minor", "--sha", "abc123")]
    [InlineData("verify-lock-coverage", "verify-lock-coverage", "--repo-root", "/repo")]
    [InlineData("create-candidate", "create-candidate", "--version", "1.2.3-alpha.1", "--baseline-version", "1.2.2", "--repo-root", "/repo")]
    [InlineData("validate-candidate", "validate-candidate", "--repo-root", "/repo", "--version", "1.2.3-alpha.1", "--baseline-version", "1.2.2", "--aot")]
    [InlineData("consume-candidate", "consume-candidate", "--candidate", "candidate.json", "--output", "evidence.json", "--aot", "--repo-root", "/repo")]
    [InlineData("consume-candidate", "consume-candidate", "--candidate-directory", "artifacts/candidate", "--aot")]
    [InlineData("consume-packages", "consume-packages", "--feed", "packages", "--version", "1.2.3", "--aot", "--repo-root", "/repo")]
    [InlineData("verify-consumer", "verify-consumer", "--candidate", "candidate.json", "--solution", "App.slnx", "--output", "evidence.json", "--repo-root", "/repo", "--", "dotnet", "test", "--solution", "App.slnx")]
    [InlineData("verify-consumer", "verify-consumer", "--candidate", "candidate.json", "--recipe", "steps.json")]
    public static void Command_lines_dispatch_to_their_command(string command, params string[] args)
    {
        // Act
        var parseResult = VersioningCommandLineRunner.Parse(args);

        // Assert
        parseResult.Errors.ShouldBeEmpty();
        parseResult.CommandResult.Command.Name.ShouldBe(command);
        var action = parseResult.CommandResult.Command.Action.ShouldNotBeNull();
        parseResult.Action.ShouldBeSameAs(action);
    }

    [Theory]
    [InlineData("--version-kind", "prerelease", "calculate", "--run-number", "7")]
    [InlineData("--version-kind", "stable", "calculate", "--version-kind", "stable")]
    [InlineData("--run-number", "7.1", "calculate", "--run-number", "7.1")]
    [InlineData("--sha", "abc123", "calculate", "--run-number", "7", "--sha", "abc123")]
    [InlineData("--sha", "abc123", "compute", "--base", "0.1.0", "--sha", "abc123")]
    [InlineData("--repo-root", ".", "calculate", "--run-number", "7")]
    [InlineData("--release-phase", "alpha", "check-api-compatibility")]
    [InlineData("--output-root", "artifacts/api-compat", "check-api-compatibility")]
    [InlineData("--output-root", "artifacts/packages/local", "pack")]
    [InlineData("--output-dir", "artifacts/release-prep", "prepare-release", "--version", "1.2.3", "--package-dir", "packages")]
    public static void String_options_bind_values_and_defaults(string option, string expected, params string[] args)
    {
        // Act
        var parseResult = VersioningCommandLineRunner.Parse(args);
        var value = parseResult.GetValue<string>(option);

        // Assert
        parseResult.Errors.ShouldBeEmpty();
        value.ShouldBe(expected);
    }

    [Theory]
    [InlineData(true, "consume-candidate", "--candidate-directory", "artifacts/candidate", "--aot")]
    [InlineData(true, "consume-candidate", "--candidate", "candidate.json", "--aot")]
    [InlineData(false, "consume-candidate", "--candidate-directory", "artifacts/candidate")]
    [InlineData(true, "validate-candidate", "--aot")]
    [InlineData(false, "validate-candidate")]
    [InlineData(true, "consume-packages", "--feed", "packages", "--version", "1.2.3", "--aot")]
    [InlineData(false, "consume-packages", "--feed", "packages", "--version", "1.2.3")]
    public static void Aot_option_binds_true_only_when_present(bool expected, params string[] args)
    {
        // Act
        var parseResult = VersioningCommandLineRunner.Parse(args);
        var aot = parseResult.GetValue<bool>("--aot");

        // Assert
        parseResult.Errors.ShouldBeEmpty();
        aot.ShouldBe(expected);
    }

    [Fact]
    public static void Semantic_version_options_bind_parsed_versions()
    {
        // Act
        var parseResult = VersioningCommandLineRunner.Parse("create-candidate", "--version", "1.2.3-alpha.1+sha.abc", "--baseline-version", "1.2.2");
        var version = parseResult.GetValue<SemanticVersion>("--version");
        var baselineVersion = parseResult.GetValue<SemanticVersion>("--baseline-version");

        // Assert
        parseResult.Errors.ShouldBeEmpty();
        version.ShouldBe(new SemanticVersion(1, 2, 3, "alpha.1", "sha.abc"));
        baselineVersion.ShouldBe(new SemanticVersion(1, 2, 2));
    }

    [Fact]
    public static void Classify_commit_accepts_a_message_split_across_arguments()
    {
        // Act
        var parseResult = VersioningCommandLineRunner.Parse("classify-commit", "feat(api)!:", "remove", "route");
        var message = parseResult.GetValue<string[]>("message");

        // Assert
        parseResult.Errors.ShouldBeEmpty();
        message.ShouldBe(["feat(api)!:", "remove", "route"]);
    }

    [Fact]
    public static async Task Diagram_directive_parses_command_lines_without_running_them()
    {
        // Arrange
        var missing = Path.Combine(Path.GetTempPath(), "sharedkernel-missing-candidate-" + Guid.NewGuid().ToString("N"));

        // Act
        var valid = await VersioningCommandLineRunner.Invoke(
            ["[diagram]", "consume-candidate", "--candidate-directory", missing, "--aot"],
            TestContext.Current.CancellationToken);
        var misspelled = await VersioningCommandLineRunner.Invoke(
            ["[diagram]", "consume-candidate", "--candidate-directry", missing, "--aot"],
            TestContext.Current.CancellationToken);

        // Assert
        valid.ExitCode.ShouldBe(0, "The command line parses, and [diagram] only prints how.");
        valid.Error.ShouldBe(string.Empty, "Running consume-candidate would report that the candidate directory does not exist.");
        valid.Output.ShouldContain("[ consume-candidate ", StringComparison.Ordinal);
        misspelled.ExitCode.ShouldBe(1, "A command line that does not parse exits 1, as a parse error does without [diagram].");
        misspelled.Error.ShouldNotContain("Candidate directory does not exist", StringComparison.Ordinal);
        misspelled.Output.ShouldContain("--candidate-directry", StringComparison.Ordinal);
    }

    [Fact]
    public static async Task Diagram_directive_parses_a_consumer_command_after_the_separator_without_running_it()
    {
        // Arrange
        var missing = Path.Combine(Path.GetTempPath(), "sharedkernel-missing-candidate-" + Guid.NewGuid().ToString("N"), "candidate.json");

        // Act
        var valid = await VersioningCommandLineRunner.Invoke(
            ["[diagram]", "verify-consumer", "--candidate", missing, "--", "dotnet", "test", "--solution", "App.slnx", "--output", "child.json"],
            TestContext.Current.CancellationToken);
        var misspelled = await VersioningCommandLineRunner.Invoke(
            ["[diagram]", "verify-consumer", "--candidat", missing, "--", "dotnet", "test"],
            TestContext.Current.CancellationToken);

        // Assert
        valid.ExitCode.ShouldBe(0, "Options after -- belong to the consumer command, and [diagram] only prints how the line parses.");
        valid.Error.ShouldBe(string.Empty);
        valid.Output.ShouldContain("[ verify-consumer ", StringComparison.Ordinal);
        valid.Output.ShouldContain("<dotnet> <test> <--solution> <App.slnx> <--output> <child.json>", StringComparison.Ordinal);
        misspelled.ExitCode.ShouldBe(1);
        misspelled.Output.ShouldContain("--candidat", StringComparison.Ordinal);
    }

    [Fact]
    public static async Task Command_failures_exit_with_code_2_and_report_on_standard_error()
    {
        // Act
        var result = await VersioningCommandLineRunner.Invoke(["classify-commit", "invalid"], TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldBe(string.Empty);
        result.Error.ShouldStartWith("Error: ", StringComparison.Ordinal);
    }

    [Fact]
    public static async Task Consume_candidate_writes_child_process_output_to_standard_error()
    {
        // Arrange
        var sampleOutput = "Consumed sample " + Guid.NewGuid().ToString("N");
        var resultPrefix = "Package consumption checks passed. Evidence workspace: ";
        using var temporary = new TemporaryReleasePrepDirectory();
        var manifest = temporary.WriteCandidate();
        await temporary.WriteConsumptionSamples(sampleOutput, TestContext.Current.CancellationToken);

        // Act
        var result = await VersioningCommandLineRunner.Invoke(
            ["consume-candidate", "--candidate", manifest, "--repo-root", temporary.Root],
            TestContext.Current.CancellationToken);
        using var evidence = new EvidenceWorkspaces(result);

        // Assert
        var succeeded = result.ExitCode == 0;
        succeeded.ShouldBeTrue($"consume-candidate exited with {result.ExitCode}. Standard error:{Environment.NewLine}{result.Error}");
        result.Error.ShouldContain(sampleOutput, StringComparison.Ordinal);
        result.Output.ShouldNotContain(sampleOutput, StringComparison.Ordinal);
        result.Output.ShouldStartWith(resultPrefix, StringComparison.Ordinal);
        Directory.Exists(result.Output[resultPrefix.Length..].Trim()).ShouldBeTrue();
    }

    [Fact]
    public static void Workflow_versioning_command_lines_dispatch_to_a_command()
    {
        // Arrange
        var workflow = Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), ".github", "workflows", "ci.yml");
        var commandLines = CallerCommandLine.ReadWorkflowCommandLines(workflow);

        // Act
        var parseResults = commandLines.Select(static line => VersioningCommandLineRunner.Parse(CallerCommandLine.Split(line))).ToArray();

        // Assert
        commandLines.ShouldContain(static line => line.StartsWith("calculate ", StringComparison.Ordinal));
        commandLines.ShouldContain(static line => line.StartsWith("create-candidate ", StringComparison.Ordinal));
        commandLines.ShouldContain(static line => line.StartsWith("consume-candidate ", StringComparison.Ordinal));
        foreach (var parseResult in parseResults)
        {
            parseResult.Errors.ShouldBeEmpty();
            var action = parseResult.CommandResult.Command.Action.ShouldNotBeNull();
            parseResult.Action.ShouldBeSameAs(action);
        }
    }

    [Fact]
    public static void Readme_command_lines_dispatch_to_their_command()
    {
        // Arrange
        var readme = Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "tools", "SharedKernel.Versioning.Tool", "README.md");
        var commandLines = CallerCommandLine.ReadReadmeCommandLines(readme);

        // Act
        var parsed = commandLines
            .Select(static commandLine => (CommandLine: commandLine, Arguments: CallerCommandLine.Split(commandLine)))
            .Select(static entry => (entry.CommandLine, Expected: entry.Arguments[0], Result: VersioningCommandLineRunner.Parse(entry.Arguments)))
            .ToArray();

        // Assert
        commandLines.ShouldContain(static line => line.StartsWith("compute ", StringComparison.Ordinal), "The piped compute example, which reads standard input, is a README command line.");
        commandLines.ShouldContain(static line => line.StartsWith("prepare-release ", StringComparison.Ordinal), "The redirected prepare-release example, which reads standard input, is a README command line.");
        parsed.ShouldAllSatisfy(static entry =>
        {
            entry.Result.Errors.ShouldBeEmpty();
            CallerCommandLine.Selection(entry.Result).ShouldBe(entry.Expected);
        });
    }

    [Fact]
    public static void Readme_usage_synopsis_names_every_command_with_options_it_accepts()
    {
        // Arrange
        var readme = Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "tools", "SharedKernel.Versioning.Tool", "README.md");
        var rootCommand = VersioningCommandLineRunner.Create();

        // Act
        var synopses = CallerCommandLine.ReadReadmeSynopses(readme);
        var unknown = CallerCommandLine.FindUnknownOptions(rootCommand, synopses);

        // Assert
        synopses.Select(static synopsis => synopsis.Command).ShouldBe(CommandNames.Except(["check-public-api-baselines", "validate-package-metadata", "verify-lock-coverage"]), "A synopsis without placeholders is a runnable command line, which the README command line scan parses.");
        unknown.ShouldBeEmpty();
    }

    [Fact]
    public static async Task Readme_synopsis_scan_reports_options_that_the_command_does_not_accept()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var readme = Path.Combine(directory.Path, "README.md");
        await File.WriteAllLinesAsync(
            readme,
            [
                "dotnet release compute --base <version> [--prerelease <label>] [--missing <value>] < messages",
                "dotnet release consume-candidate (--candidate <path> | --candidate-directory <path>) [--aot]",
                "dotnet release unknown-command [--sha <sha>]",
                "`dotnet release <command> --help` describes each option.",
            ],
            TestContext.Current.CancellationToken);
        var rootCommand = VersioningCommandLineRunner.Create();

        // Act
        var synopses = CallerCommandLine.ReadReadmeSynopses(readme);
        var unknown = CallerCommandLine.FindUnknownOptions(rootCommand, synopses);

        // Assert
        synopses.Select(static synopsis => synopsis.Command).ShouldBe(["compute", "consume-candidate", "unknown-command"]);
        unknown.ShouldBe(["compute --missing", "unknown-command"]);
    }

    [Fact]
    public static async Task Readme_scan_reads_inline_code_and_local_tool_command_lines()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var readme = Path.Combine(directory.Path, "README.md");
        await File.WriteAllLinesAsync(
            readme,
            [
                "Run `dotnet release check-public-api-baselines` before packing.",
                "dotnet tool run release validate-package-metadata",
                "dotnet tool run release -- --help",
                "`dotnet release <command> --help` describes each option.",
            ],
            TestContext.Current.CancellationToken);

        // Act
        var commandLines = CallerCommandLine.ReadReadmeCommandLines(readme);

        // Assert
        commandLines.ShouldBe(["check-public-api-baselines", "validate-package-metadata", "--help"]);
    }

    [Theory]
    [InlineData("Install dotnet release before packing.")]
    [InlineData("Run `echo dotnet release check-public-api-baselines` before packing.")]
    [InlineData("dotnet tool run release --help")]
    [InlineData("dotnet tool run release classify-commit -h")]
    [InlineData("dotnet run --project tools/SharedKernel.Versioning.Tool -c Release")]
    public static async Task Readme_scan_rejects_tool_text_that_is_not_a_runnable_command_line(string line)
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var readme = Path.Combine(directory.Path, "README.md");
        await File.WriteAllLinesAsync(readme, [line], TestContext.Current.CancellationToken);

        // Act
        var action = () => CallerCommandLine.ReadReadmeCommandLines(readme);

        // Assert
        action.ShouldThrow<InvalidOperationException>().Message.ShouldContain("is not a runnable command line", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("has-breaking-change-marker", "--output=x")]
    [InlineData("has-breaking-change-marker", "--", "--output=x")]
    [InlineData("has-breaking-change-marker", "-p")]
    [InlineData("has-breaking-change-marker", "")]
    [InlineData("has-breaking-change-marker", " ")]
    public static void Breaking_change_marker_rejects_a_range_that_git_would_not_read_as_a_revision(params string[] args)
    {
        // Act
        var parseResult = VersioningCommandLineRunner.Parse(args);

        // Assert
        parseResult.Errors.ShouldHaveSingleItem().Message.ShouldBe(
            "<git-range> requires a revision range that is not empty and does not start with '-'.");
    }

    [Fact]
    public static async Task Failure_after_cancellation_exits_with_code_1_without_output()
    {
        // Arrange
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var input = new CancelingTextReader(cancellation, new InvalidOperationException("Command failed (130): git log"));

        // Act
        var result = await VersioningCommandLineRunner.Invoke(["compute", "--base", "0.1.0"], input, cancellation.Token);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldBe(string.Empty);
        result.Error.ShouldBe(string.Empty);
    }
}
