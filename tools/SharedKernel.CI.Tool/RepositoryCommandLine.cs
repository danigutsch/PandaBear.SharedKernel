using System.CommandLine;
using System.CommandLine.Parsing;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using SharedKernel.CI.Forgejo;
using SharedKernel.CI.GitHub;
using SharedKernel.CommandLine;
using SharedKernel.Forge;
using SharedKernel.Forgejo;
using SharedKernel.GitHub;
using SharedKernel.InputNormalization;

namespace SharedKernel.CI.Tool;

/// <summary>Builds the <c>ci</c> command tree.</summary>
internal static partial class RepositoryCommandLine
{
    /// <summary>Exit code for a failed selection, run, generation, installation, coverage check, staging, commit message check, or mutation run.</summary>
    private const int FailureExitCode = 2;

    /// <summary>The largest <c>--keep</c> of <c>prune-prereleases</c>.</summary>
    private const int MaxKeep = 10_000;

    /// <summary>Creates the command tree.</summary>
    /// <param name="workingDirectory">Directory that relative <c>--root</c>, <c>--event</c>, and <c>--file</c> paths resolve from.</param>
    /// <param name="services">What the commands use to reach processes, the network, the environment, and the clock.</param>
    public static RootCommand Create(string workingDirectory, CiToolServices services)
    {
        var machine = services.Machine;
        var root = new RootCommand(
            "Selects and runs affected test projects, records their durations, checks changed projects without sockets, generates OpenAPI documents, installs Playwright browsers, verifies changed-code coverage, stages package candidates, publishes job images, updates job image pins, packs candidate archives, prunes old prereleases, reruns cancelled duplicate workflow runs and the pull request runs of a commit, verifies commit messages, finds trees that already passed, and runs mutation tests.");

        // WHY: Consumer caller tests parse command lines with [diagram] without running them.
        root.Directives.Add(new DiagramDirective());
        root.Subcommands.Add(CreateSelect(workingDirectory, machine));
        root.Subcommands.Add(CreateVerifyFormat(workingDirectory, machine));
        JobImageCommands.Add(root, workingDirectory, services);
        root.Subcommands.Add(CreateRun(workingDirectory, machine));
        root.Subcommands.Add(CreateLocalCheck(workingDirectory, machine));
        root.Subcommands.Add(CreateOpenApi(workingDirectory, machine));
        root.Subcommands.Add(CreateInstallPlaywright(workingDirectory, machine));
        root.Subcommands.Add(CreateCoverage(workingDirectory, machine));
        root.Subcommands.Add(CandidateCommands.CreateStage(workingDirectory, services));
        root.Subcommands.Add(CandidateCommands.CreateAdopt(workingDirectory, services));
        root.Subcommands.Add(CandidateToolCommand.Create(workingDirectory, services));
        root.Subcommands.Add(CandidateCommands.CreatePack(workingDirectory));
        CandidateCommands.AddToolAssets(root, workingDirectory);
        root.Subcommands.Add(CreatePrunePrereleases(services));
        root.Subcommands.Add(CreateVerifyCommitMessage(workingDirectory));
        root.Subcommands.Add(CreateVerifyRestoreWarnings(workingDirectory));
        root.Subcommands.Add(CreateWarningSummary(workingDirectory));
        root.Subcommands.Add(CreateWarningReport(workingDirectory));
        root.Subcommands.Add(CreateRunMutationTests(workingDirectory, machine));
        root.Subcommands.Add(CreatePlanMutationTests(workingDirectory));
        root.Subcommands.Add(CreateVerifyMutationScore(workingDirectory));
        root.Subcommands.Add(CreateRecordTestDurations(workingDirectory));
        root.Subcommands.Add(CreateResolveBase(workingDirectory, machine));
        WorkflowRunCommands.Add(root, workingDirectory, services);
        return root;
    }

    private static Command CreateResolveBase(string workingDirectory, CiMachine machine)
    {
        var eventOption = new Option<string>("--event") { Description = "Event name that started the run: pull_request, push or merge_group; any other event resolves to an empty revision.", HelpName = "name", Required = true };
        var pushBeforeOption = new Option<string>("--push-before") { Description = "The before commit of the push event.", HelpName = "object-id" };
        var mergeGroupBaseOption = new Option<string>("--merge-group-base") { Description = "The base commit of the merge group event.", HelpName = "object-id" };
        var githubOutputOption = PathOption("--github-output", "GitHub Actions output file that receives base_sha. Relative to the root.", "path");
        var rootOption = CreateRootOption(workingDirectory);
        var command = new Command(
            "resolve-base",
            "Resolve the base revision of the change selection from the event: the first parent of the pull request merge commit, the commit before a push, or the merge group base. Writes it, empty when there is none, so select reads every project.")
        {
            eventOption,
            pushBeforeOption,
            mergeGroupBaseOption,
            githubOutputOption,
            rootOption,
        };
        command.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (output, _) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                var revision = await CiBaseRevision.Resolve(
                    machine,
                    root,
                    parseResult.GetRequiredValue(eventOption),
                    parseResult.GetValue(pushBeforeOption) ?? string.Empty,
                    parseResult.GetValue(mergeGroupBaseOption) ?? string.Empty,
                    ct).ConfigureAwait(false);
                if (parseResult.GetValue(githubOutputOption) is { } githubOutput)
                {
                    await new GitHubActionsOutputs(Path.GetFullPath(githubOutput, root))
                        .Write([new("base_sha", revision)], ct).ConfigureAwait(false);
                }

                await output.WriteLineAsync(revision.AsMemory(), ct).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreatePlanMutationTests(string workingDirectory)
    {
        var rootOption = CreateRootOption(workingDirectory);
        var configOption = PathOption("--config", "Plan only this entry of mutation.configFiles, written as listed. Without it, every entry is planned.", "path");
        var command = new Command(
            "plan-mutation-tests",
            "Print the jobs of a mutation run as a JSON array: one for each Stryker.NET config of .config/sharedkernel-ci.json, or one for each shard of a config whose project has more source lines than mutation.shardSourceLines.")
        {
            rootOption,
            configOption,
        };
        command.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (output, _) => await MutationTestRunner.Plan(rootOption.GetExistingDirectory(parseResult), output, parseResult.GetValue(configOption), ct).ConfigureAwait(false),
            ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateRecordTestDurations(string workingDirectory)
    {
        var rootOption = CreateRootOption(workingDirectory);
        var evidenceOption = PathOption("--evidence", "Directory that holds the test.log files that run retains, in any depth, such as the downloaded evidence artifacts of a full run. Relative to the root.", "directory");
        evidenceOption.Required = true;
        var command = new Command(
            "record-test-durations",
            "Write .config/test-durations.json, the measured test seconds of each test project that slices[].shardSeconds packs into shards, from the test logs of earlier runs.")
        {
            rootOption,
            evidenceOption,
        };
        command.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (output, _) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                await TestDurations.Record(root, Path.GetFullPath(parseResult.GetRequiredValue(evidenceOption), root), output, ct).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateVerifyMutationScore(string workingDirectory)
    {
        var rootOption = CreateRootOption(workingDirectory);
        var configOption = PathOption("--config", "Check only this entry of mutation.configFiles, written as listed. Without it, every entry is checked.", "path");
        var reportsOption = PathOption("--reports", "Directory that holds the Stryker mutation-report.json files, in any depth. Relative to the root. Defaults to the root.", "path");
        var command = new Command(
            "verify-mutation-score",
            "Print the mutation score of each Stryker.NET config from its reports as a Markdown table, and fail when a config has no complete report, a score is below mutation.minimumScores, or an entry of the mutation.exemptions file matches no surviving mutant.")
        {
            rootOption,
            configOption,
            reportsOption,
        };
        command.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (output, _) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                await MutationTestRunner.VerifyScore(root, Path.GetFullPath(Path.Combine(root, parseResult.GetValue(reportsOption) ?? ".")), output, parseResult.GetValue(configOption), ct).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateRunMutationTests(string workingDirectory, CiMachine machine)
    {
        var rootOption = CreateRootOption(workingDirectory);
        var configOption = PathOption(
            "--config",
            "Run only this entry of mutation.configFiles, written as listed, such as tests/Core.Tests/stryker-config.json. Without it, every entry runs in order.",
            "path");
        var shardOption = new Option<string>("--shard")
        {
            Description = "Run only this shard of the config that --config names, as <index>/<count> from plan-mutation-tests, such as 2/9.",
            HelpName = "index/count",
        };
        var command = new Command(
            "run-mutation-tests",
            "Run each Stryker.NET config of .config/sharedkernel-ci.json in order, or the one --config names, with the configured dotnet-stryker installed on demand, and stop at the first failure.")
        {
            rootOption,
            configOption,
            shardOption,
        };
        command.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (output, _) => await new MutationTestRunner(machine).Run(rootOption.GetExistingDirectory(parseResult), output, parseResult.GetValue(configOption), parseResult.GetValue(shardOption), ct).ConfigureAwait(false),
            ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateSelect(string workingDirectory, CiMachine machine)
    {
        var baseOption = new Option<string>("--base")
        {
            Description = "Git object ID of the revision to compare with HEAD. Without one, an invalid one, or one that is not an ancestor of HEAD, every test project is selected.",
            HelpName = "object-id",
        };
        var githubOutputOption = PathOption(
            "--github-output",
            "GitHub Actions output file that receives build_required, documentation_only, full_validation, matrix, and <slice>_required. Relative to the root.",
            "path");
        var candidateExclusionOption = new Option<string>("--candidate-excluded-source")
        {
            Description = "Verified package source exclusion. The supported benchmarks/**/*.cs value allows candidate_required=false for existing benchmark source edits.",
            HelpName = "pattern",
        };
        var rootOption = CreateRootOption(workingDirectory);
        var selectionOption = CreateSelectionOption();
        var command = new Command(
            "select", "Select the build and test projects affected since a base revision, as .config/sharedkernel-ci.json configures, and write the validation plan.")
        {
            baseOption,
            githubOutputOption,
            candidateExclusionOption,
            rootOption,
            selectionOption,
        };
        command.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (output, error) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                await new TestSelector(machine).Select(
                    root,
                    Path.GetFullPath(parseResult.GetRequiredValue(selectionOption), root),
                    parseResult.GetValue(baseOption),
                    parseResult.GetValue(candidateExclusionOption),
                    parseResult.GetValue(githubOutputOption) is { } githubOutput ? new GitHubActionsOutputs(Path.GetFullPath(githubOutput, root)) : null,
                    output,
                    error,
                    ct).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateVerifyFormat(string workingDirectory, CiMachine machine)
    {
        var rootOption = CreateRootOption(workingDirectory);
        var selectionOption = CreateSelectionOption();
        var reportOption = PathOption("--report", "Directory for the formatter's JSON report. Relative to the root.", "directory");
        var command = new Command("verify-format", "Verify formatting using the current checkout's validation plan.")
        {
            rootOption,
            selectionOption,
            reportOption,
        };
        command.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (output, _) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                var selection = Path.GetFullPath(parseResult.GetRequiredValue(selectionOption), root);
                await new FormatVerifier(machine).Run(root, selection, parseResult.GetValue(reportOption), output, ct).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false));
        return command;
    }

    private static Option<string[]> CreateSliceOption()
    {
        var sliceOption = new Option<string[]>("--slice")
        {
            Description = "Slice whose selected test projects run; repeat it to run several slices in one test run. Without it, every required slice runs.",
            HelpName = "name",
        };
        sliceOption.Validators.Add(static result =>
        {
            if (result.GetValueOrDefault<string[]>() is { } slices && slices.Any(static slice => !CiConfigurationFile.IsSliceName(slice)))
            {
                result.AddError("--slice requires a slice name: lowercase letters and digits in words separated by '-'.");
            }
        });
        return sliceOption;
    }

    private static Option<string?> CreateSliceShardOption() =>
        new("--shard")
        {
            Description = "Shard of the one --slice to run, as <index>/<count>, when the selection splits that slice; the matrix output of select lists the shards.",
            HelpName = "index/count",
        };

    // WHY: A matrix entry of an unsplit slice has an empty shard, so one command line serves both: empty is no shard.
    private static string? ShardOf(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private static Command CreateRun(string workingDirectory, CiMachine machine)
    {
        var sliceOption = CreateSliceOption();
        var sliceShardOption = CreateSliceShardOption();
        var configurationOption = CreateConfigurationOption("Release");
        var coverageOption = new Option<bool>("--coverage")
        {
            Description = "Collect Cobertura coverage per test project and fail when a selected test project produced no report.",
        };
        var coverageEvidenceOption = new Option<bool>("--coverage-evidence")
        {
            Description = "Bind fresh Cobertura reports to the current Git index tree. Requires --coverage.",
        };
        var playwrightOption = new Option<bool>("--install-playwright")
        {
            Description = "Install the Playwright browsers that the selected slices configure before the tests run.",
        };
        var dependenciesOption = new Option<bool>("--playwright-dependencies")
        {
            Description = "Also install the operating system dependencies of the Playwright browsers. Requires --install-playwright.",
        };
        var excludeTraitOption = new Option<string[]>("--exclude-trait")
        {
            Description = "Leave out the tests with this xUnit trait, as name=value. Repeat for several traits.",
            HelpName = "name=value",
            AllowMultipleArgumentsPerToken = false,
        };
        excludeTraitOption.Validators.Add(static result =>
        {
            if (result.GetValueOrDefault<string[]>() is { } traits && traits.Any(static trait => !IsTraitFilter(trait)))
            {
                result.AddError("--exclude-trait requires name=value: a non-empty name and value without whitespace, and a name that does not start with '-'.");
            }
        });
        var summaryOption = PathOption("--github-summary", "GitHub Actions step summary file that receives the phases. Relative to the root.", "path");
        var rootOption = CreateRootOption(workingDirectory);
        var selectionOption = CreateSelectionOption();
        var command = new Command(
            "run",
            "Restore, build, and test the selected test projects of the validation plan through one solution filter, after the slices' OpenAPI targets and Playwright browsers, with the slices' services running during the tests.")
        {
            sliceOption,
            sliceShardOption,
            configurationOption,
            coverageOption,
            coverageEvidenceOption,
            playwrightOption,
            dependenciesOption,
            excludeTraitOption,
            summaryOption,
            rootOption,
            selectionOption,
        };
        command.Validators.Add(result =>
        {
            if (result.GetValue(coverageEvidenceOption) && !result.GetValue(coverageOption))
            {
                result.AddError("--coverage-evidence requires --coverage.");
            }

            if (result.GetValue(dependenciesOption) && !result.GetValue(playwrightOption))
            {
                result.AddError("--playwright-dependencies requires --install-playwright.");
            }

            if (result.GetValue(sliceOption) is { } slices && slices.Distinct(StringComparer.Ordinal).Count() != slices.Length)
            {
                result.AddError("--slice repeats a slice.");
            }
        });
        command.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (output, error) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                await new SliceRunner(machine).Run(
                    root,
                    Path.GetFullPath(parseResult.GetRequiredValue(selectionOption), root),
                    new SliceRunOptions(
                        parseResult.GetValue(sliceOption) ?? [],
                        parseResult.GetRequiredValue(configurationOption),
                        parseResult.GetValue(coverageOption),
                        parseResult.GetValue(playwrightOption),
                        parseResult.GetValue(dependenciesOption),
                        parseResult.GetValue(excludeTraitOption) ?? [])
                    {
                        CoverageEvidence = parseResult.GetValue(coverageEvidenceOption),
                        Shard = ShardOf(parseResult.GetValue(sliceShardOption)),
                    },
                    parseResult.GetValue(summaryOption) is { } summary ? new GitHubActionsStepSummary(Path.GetFullPath(summary, root)) : null,
                    output,
                    error,
                    ct).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateLocalCheck(string workingDirectory, CiMachine machine)
    {
        var baseOption = new Option<string>("--base")
        {
            Description = "Revision to compare with HEAD and the working tree, such as origin/main. Without one, every test project is selected.",
            HelpName = "revision",
        };
        var configurationOption = CreateConfigurationOption("Debug");
        var strictOption = new Option<bool>("--strict")
        {
            Description = "Fail when a lane could not run, or a selected test project could not be run, instead of only reporting it.",
        };
        var timeoutOption = new Option<int>("--timeout-minutes")
        {
            Description = "How long each child process may run before it is killed and its lane fails.",
            HelpName = "minutes",
            DefaultValueFactory = static _ => 30,
            CustomParser = static result => ParseWholeNumber(result, 1, 1440, "--timeout-minutes requires 1 to 1440.", 30),
        };
        var rootOption = CreateRootOption(workingDirectory);
        var selectionOption = PathOption("--selection", "Directory for the plan, the solution filter, and the lane logs, relative to the root.", "directory");
        selectionOption.DefaultValueFactory = static _ => "TestResults/local-check";
        var testArguments = new Argument<string[]>("test-arguments")
        {
            Description = "Arguments after -- for every selected test executable, such as --filter-trait name=value.",
            Arity = ArgumentArity.ZeroOrMore,
        };
        var command = new Command(
            "local-check",
            "Check the changed projects without a Unix domain socket: whitespace in folder mode, a build with node reuse off, and the built test executables run directly, then report what could not run.")
        {
            baseOption,
            configurationOption,
            strictOption,
            timeoutOption,
            rootOption,
            selectionOption,
            testArguments,
        };
        command.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (output, error) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                await new LocalCheckRunner(machine).Run(
                    root,
                    Path.GetFullPath(parseResult.GetRequiredValue(selectionOption), root),
                    new LocalCheckOptions(
                        parseResult.GetValue(baseOption),
                        parseResult.GetRequiredValue(configurationOption),
                        parseResult.GetValue(strictOption),
                        parseResult.GetValue(testArguments) ?? [],
                        TimeSpan.FromMinutes(parseResult.GetValue(timeoutOption))),
                    output,
                    error,
                    ct).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false));
        return command;
    }

    private static bool IsTraitFilter(string trait)
    {
        var separator = trait.IndexOf('=', StringComparison.Ordinal);
        return separator > 0
            && separator < trait.Length - 1
            && trait[0] != '-'
            && !trait.AsSpan().ContainsAnyWhiteSpace();
    }

    private static Command CreateOpenApi(string workingDirectory, CiMachine machine)
    {
        var command = new Command("openapi", "Generate OpenAPI documents, or refresh their committed copies, with the targets in .config/sharedkernel-ci.json.");
        command.Subcommands.Add(CreateOpenApiAction("generate", "Build the OpenAPI targets with their generate property.", refresh: false));
        command.Subcommands.Add(CreateOpenApiAction("refresh", "Build the OpenAPI targets with their refresh property, which also updates the committed copies.", refresh: true));
        return command;

        Command CreateOpenApiAction(string name, string description, bool refresh)
        {
            var targetOption = new Option<string[]>("--target")
            {
                Description = "OpenAPI target to build; repeat it for several. Without it, every configured target is built.",
                HelpName = "name",
            };
            targetOption.Validators.Add(static result =>
            {
                if (result.GetValueOrDefault<string[]>() is { } targets && targets.Any(static target => !CiConfigurationFile.IsName(target)))
                {
                    result.AddError("--target requires a target name: lowercase letters and digits in words separated by '-'.");
                }
            });
            var rootOption = CreateRootOption(workingDirectory);
            var action = new Command(name, description) { targetOption, rootOption };
            action.SetAction(async (parseResult, ct) => await Execute(
                parseResult,
                async (_, error) => await new OpenApiGenerator(machine).Generate(
                    rootOption.GetExistingDirectory(parseResult), parseResult.GetValue(targetOption) ?? [], refresh, error, ct).ConfigureAwait(false),
                ct).ConfigureAwait(false));
            return action;
        }
    }

    private static Command CreateInstallPlaywright(string workingDirectory, CiMachine machine)
    {
        var projectOption = PathOption("--project", "Built project whose output holds playwright.ps1. Relative to the root.", "path");
        projectOption.Required = true;
        var browserOption = new Option<string[]>("--browser")
        {
            Description = "Browser to install, such as chromium; repeat it for several. Without it, Playwright installs its default browsers.",
            HelpName = "name",
        };
        browserOption.Validators.Add(static result =>
        {
            if (result.GetValueOrDefault<string[]>() is { } browsers && browsers.Any(static browser => !CiConfigurationFile.IsBrowser(browser)))
            {
                result.AddError("--browser requires a browser name: lowercase letters, digits, and '-', starting with a letter.");
            }
        });
        var dependenciesOption = new Option<bool>("--with-dependencies")
        {
            Description = "Also install the operating system dependencies of the browsers.",
        };
        var onlyShellOption = new Option<bool>("--only-shell")
        {
            Description = "Install only the headless shell of Chromium, not the full browser. For tests that never run headed.",
        };
        var configurationOption = CreateConfigurationOption(null);
        var rootOption = CreateRootOption(workingDirectory);
        var command = new Command(
            "install-playwright", "Install Playwright browsers with the playwright.ps1 in the build output of a project, found through its evaluated OutputPath.")
        {
            projectOption,
            browserOption,
            dependenciesOption,
            onlyShellOption,
            configurationOption,
            rootOption,
        };
        command.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (_, error) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                await error.WriteAsync(await new PlaywrightInstaller(machine).Install(
                    root,
                    parseResult.GetRequiredValue(projectOption),
                    parseResult.GetValue(browserOption) ?? [],
                    parseResult.GetValue(dependenciesOption),
                    parseResult.GetValue(onlyShellOption),
                    parseResult.GetValue(configurationOption),
                    error,
                    ct).ConfigureAwait(false)).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateCoverage(string workingDirectory, CiMachine machine)
    {
        var command = new Command(
            "coverage", "Measure staged coverage, record Release symbols, and verify committed coverage using .config/sharedkernel-ci.json.");

        var recordOutput = PathOption("--output", "Symbol evidence file to write. Relative to the root.", "file");
        recordOutput.DefaultValueFactory = static _ => CoverageVerifier.DefaultSymbolEvidencePath;
        var recordRoot = CreateRootOption(workingDirectory);
        var record = new Command(
            "record-symbols", "Record HEAD and the SHA-256 hash of every Release portable PDB under the configured symbol directories.")
        {
            recordOutput,
            recordRoot,
        };
        record.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (output, _) => await new CoverageVerifier(machine).RecordSymbols(
                recordRoot.GetExistingDirectory(parseResult), parseResult.GetRequiredValue(recordOutput), output, ct).ConfigureAwait(false),
            ct).ConfigureAwait(false));

        command.Subcommands.Add(record);
        command.Subcommands.Add(CreateVerifyCoverage(workingDirectory, machine));
        command.Subcommands.Add(CreateMeasureStagedCoverage(workingDirectory, machine));
        return command;
    }

    private static Command CreateVerifyCoverage(string workingDirectory, CiMachine machine)
    {
        var reportOption = CreateCoverageReportOption();
        var baseOption = new Option<string>("--base")
        {
            Description = "Git object ID of the revision to compare with HEAD; the lines added in <base>...HEAD count.",
            HelpName = "object-id",
        };
        var wholeRepositoryOption = new Option<bool>("--whole-repository")
        {
            Description = "Count all tracked production sources selected by the coverage policy at HEAD.",
        };

        var symbolsOption = PathOption("--symbols", "Symbol evidence that coverage record-symbols wrote for HEAD. Relative to the root.", "file");
        symbolsOption.Required = true;
        var verifyOutput = PathOption("--output", "Gate evidence file to write. Relative to the root.", "file");
        verifyOutput.DefaultValueFactory = static _ => CoverageVerifier.DefaultGateEvidencePath;
        var detailsOption = new Option<bool>("--details")
        {
            Description = "Also print the uncovered changed lines and conditions of each file, the most uncovered first.",
        };
        var detailsOutputOption = PathOption(
            "--details-output", "JSON file that receives the per-file detail whether the check passes or fails. Relative to the root.", "file");
        var verifyRoot = CreateRootOption(workingDirectory);
        var verify = new Command(
            "verify",
            "Verify the Release symbol evidence and require the configured coverage of the selected committed sources.")
        {
            reportOption,
            baseOption,
            wholeRepositoryOption,
            symbolsOption,
            verifyOutput,
            detailsOption,
            detailsOutputOption,
            verifyRoot,
        };
        verify.Validators.Add(result =>
        {
            if ((result.GetValue(baseOption) is not null) == result.GetValue(wholeRepositoryOption))
            {
                result.AddError("Specify exactly one of --base or --whole-repository.");
            }
        });
        verify.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (output, _) => await new CoverageVerifier(machine).Verify(verifyRoot.GetExistingDirectory(parseResult), parseResult.GetRequiredValue(reportOption),
                new CoverageVerificationOptions
                {
                    BaseRevision = parseResult.GetValue(baseOption),
                    SymbolEvidencePath = parseResult.GetRequiredValue(symbolsOption),
                    GateEvidencePath = parseResult.GetRequiredValue(verifyOutput),
                    Details = parseResult.GetValue(detailsOption),
                    DetailsPath = parseResult.GetValue(detailsOutputOption),
                }, output, ct).ConfigureAwait(false),
            ct).ConfigureAwait(false));
        return verify;
    }

    private static Command CreateMeasureStagedCoverage(string workingDirectory, CiMachine machine)
    {
        var reportOption = CreateCoverageReportOption(required: false);
        var evidenceOption = new Option<string[]>("--evidence")
        {
            Description = "Report evidence written by run --coverage --coverage-evidence. Relative to the root. Repeat for several runs of the same tree.",
            HelpName = "file",
        };
        evidenceOption.Validators.Add(static result =>
        {
            if (result.GetValueOrDefault<string[]>() is { } evidence && evidence.Any(string.IsNullOrWhiteSpace))
            {
                result.AddError("--evidence requires a file.");
            }
        });
        var baseOption = new Option<string?>("--base")
        {
            Description = "Full Git commit or tree object ID used as the comparison base. Defaults to HEAD.",
            HelpName = "object-id",
        };
        var rootOption = CreateRootOption(workingDirectory);
        var command = new Command("measure-staged", "Report the changed executable lines and conditions staged in the Git index.")
        {
            reportOption,
            evidenceOption,
            baseOption,
            rootOption,
        };
        command.Validators.Add(result =>
        {
            if ((result.GetValue(reportOption) is { Length: > 0 }) == (result.GetValue(evidenceOption) is { Length: > 0 }))
            {
                result.AddError("Specify either --report or --evidence.");
            }
        });
        command.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (output, _) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                var verifier = new CoverageVerifier(machine);
                var baseRevision = parseResult.GetValue(baseOption);
                await (parseResult.GetValue(evidenceOption) is { Length: > 0 } evidence
                    ? verifier.MeasureStagedWithEvidence(root, evidence, baseRevision, output, ct)
                    : verifier.MeasureStaged(root, parseResult.GetRequiredValue(reportOption), baseRevision, output, ct)).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false));
        return command;
    }

    private static Option<string[]> CreateCoverageReportOption(bool required = true)
    {
        var option = new Option<string[]>("--report")
        {
            Description = "Cobertura report, or a directory searched recursively for " + CoverageVerifier.ReportFilePattern + " reports; repeat it for several. Relative to the root.",
            HelpName = "path",
            Required = required,
        };
        option.Validators.Add(static result =>
        {
            if (result.GetValueOrDefault<string[]>() is { } reports && reports.Any(string.IsNullOrWhiteSpace))
            {
                result.AddError("--report requires a path.");
            }
        });
        return option;
    }

    private static Command CreatePrunePrereleases(CiToolServices services)
    {
        var repositoryOption = new RepositoryOption("GitHub repository whose prereleases are pruned.") { Required = true };
        var keepOption = new Option<int>("--keep")
        {
            Description = "How many of the newest prereleases stay, by creation date. Protected versions do not count toward it.",
            HelpName = "count",
            Required = true,
        };
        // WHY: The tokens are checked instead of the value: reading the value of a token that is not a number throws.
        keepOption.Validators.Add(static result =>
        {
            if (result.Tokens is not [var token]
                || !int.TryParse(token.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var keep)
                || keep is < 1 or > MaxKeep)
            {
                result.AddError($"--keep requires a whole number from 1 to {MaxKeep}.");
            }
        });
        var protectOption = new Option<string[]>("--protect")
        {
            Description = "Package version, without the v of its tag, whose prerelease always stays, such as a version that a consumer pins. Repeat for more.",
            HelpName = "version",
        };
        protectOption.Validators.Add(static result =>
        {
            foreach (var version in result.GetValueOrDefault<string[]>() ?? [])
            {
                if (!PackageVersion().IsMatch(version))
                {
                    result.AddError(
                        $"--protect requires a package version without the v of its tag and without build metadata, such as 1.0.0-alpha.1.1: {ControlCharacters.Escape(version)}.");
                }
            }
        });
        var forceOption = new Option<bool>("--force")
        {
            Description = "Delete the releases that the preview lists. Their tags stay. Without it the command only previews.",
        };
        var forgeOption = new ForgeOption("Forge that hosts --repository: github, whose token comes from GH_TOKEN or GITHUB_TOKEN, or the address of a Forgejo instance, such as https://codeberg.org, whose token comes from FORGEJO_TOKEN.") { Required = true };
        var command = new Command(
            "prune-prereleases",
            "Keep the newest prereleases of a repository and the protected versions, and delete the other prereleases but not their tags. Previews unless --force.")
        {
            repositoryOption,
            keepOption,
            protectOption,
            forceOption,
            forgeOption,
        };
        command.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (output, error) =>
            {
                var repository = parseResult.GetRequiredValue(repositoryOption);
                var force = parseResult.GetValue(forceOption);

                var releases = CreateReleaseStore(repository, parseResult.GetRequiredValue(forgeOption), force, services);
                using var disposable = releases as IDisposable;
                await PrereleasePruner.Prune(
                    new PrereleasePruningRequest(
                        repository,
                        parseResult.GetValue(keepOption),
                        [.. (parseResult.GetValue(protectOption) ?? []).Distinct(StringComparer.Ordinal)],
                        force),
                    releases,
                    output,
                    error,
                    ct).ConfigureAwait(false);
            },
            ct).ConfigureAwait(false));
        return command;
    }

    // A preview of a public repository works without a token; --force sends no request without one.
    private static IReleaseStore CreateReleaseStore(string repository, ForgeAddress forge, bool force, CiToolServices services)
    {
        if (forge.Kind == ForgeKind.Forgejo)
        {
            var forgejoToken = ForgejoToken.Find(services.GetEnvironmentVariable);
            return force && forgejoToken is null
                ? throw new InvalidOperationException($"Set FORGEJO_TOKEN to a token that may delete the releases of {repository}; --force sent no request.")
                : new ForgejoReleaseStore(services.CreateApiHandler(), forge.Server, repository, CiToolServices.UserAgent, forgejoToken);
        }

        // WHY: gh reads GH_TOKEN before GITHUB_TOKEN.
        var token = GitHubToken.Find(services.GetEnvironmentVariable);
        return force && token is null
            ? throw new InvalidOperationException(
                $"Set GH_TOKEN or GITHUB_TOKEN to a token that may delete the releases of {repository} (contents: write); --force sent no request.")
            : new GitHubReleaseStore(services.CreateApiHandler(), repository, CiToolServices.UserAgent, token);
    }

    private static Command CreateVerifyCommitMessage(string workingDirectory)
    {
        var eventOption = PathOption(
            "--event",
            "GitHub pull_request event JSON file whose title is the header and whose body holds the footers. Specify this or --file.",
            "path");
        var fileOption = PathOption(
            "--file",
            "Git commit message file, such as the one a commit-msg hook receives. Specify this or --event.",
            "path");
        var command = new Command(
            "verify-commit-message",
            "Verify that a pull request title or commit message header is a Conventional Commit header and that breaking-change footers have a description.")
        {
            eventOption,
            fileOption,
        };
        command.Validators.Add(result =>
        {
            var hasEvent = result.GetResult(eventOption) is not null;
            if (hasEvent == (result.GetResult(fileOption) is not null))
            {
                result.AddError(hasEvent
                    ? $"Options '{eventOption.Name}' and '{fileOption.Name}' cannot be combined."
                    : $"Option '{eventOption.Name}' or '{fileOption.Name}' is required.");
            }
        });
        command.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (_, _) => await (parseResult.GetValue(eventOption) is { } eventPath
                ? CommitMessageVerifier.VerifyEvent(Path.GetFullPath(eventPath, workingDirectory), ct)
                : CommitMessageVerifier.VerifyFile(Path.GetFullPath(parseResult.GetRequiredValue(fileOption), workingDirectory), ct)).ConfigureAwait(false),
            ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateVerifyRestoreWarnings(string workingDirectory)
    {
        var logOption = PathOption("--log", "Output of a dotnet restore run that reports NuGet warnings.", "path");
        logOption.Required = true;
        var summaryOption = PathOption("--summary", "GitHub Actions step summary file that receives the classification. Appended to.", "path");
        var reportOption = PathOption("--report", "File that receives the warning report for warning-summary. Replaced if it exists.", "path");
        var exceptionsOption = PathOption("--exceptions", "Warning exception ledger JSON. Findings it covers count as accepted, an expired exception is reported as blocking.", "path");
        var command = new Command(
            "verify-restore-warnings",
            "Fail when a dotnet restore log reports a NuGet vulnerability advisory of any severity or an audit that could not run; other NuGet warnings stay advisory in the summary.")
        {
            logOption,
            summaryOption,
            reportOption,
            exceptionsOption,
        };
        command.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (_, _) => await WarningReports.VerifyRestore(
                Path.GetFullPath(parseResult.GetRequiredValue(logOption), workingDirectory),
                parseResult.GetValue(summaryOption) is { } summary ? new GitHubActionsStepSummary(Path.GetFullPath(summary, workingDirectory)) : null,
                parseResult.GetValue(reportOption) is { } report ? Path.GetFullPath(report, workingDirectory) : null,
                parseResult.GetValue(exceptionsOption) is { } exceptions ? Path.GetFullPath(exceptions, workingDirectory) : null,
                ct).ConfigureAwait(false),
            ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateWarningReport(string workingDirectory)
    {
        var toolOption = new Option<string>("--tool") { Description = "Name of the producing tool, such as 'Markdown lint'.", HelpName = "name", Required = true };
        var outcomeOption = new Option<string>("--outcome")
        {
            Description = "Outcome of the step: success or failure. Pass steps.<id>.outcome; a skipped or cancelled step fails instead of reading as a pass.",
            HelpName = "outcome",
            Required = true,
        };
        var advisoryOption = new Option<int>("--advisory")
        {
            Description = "Number of advisory findings the step reported.",
            HelpName = "count",
            DefaultValueFactory = _ => 0,
            CustomParser = static result => ParseWholeNumber(result, 0, int.MaxValue, "Option '--advisory' cannot be negative.", 0),
        };
        var reportOption = PathOption("--report", "File that receives the warning report for warning-summary. Replaced if it exists.", "path");
        reportOption.Required = true;
        var command = new Command(
            "warning-report",
            "Write the warning report of a step without a log to classify, such as a linter or a test run, for warning-summary.")
        {
            toolOption,
            outcomeOption,
            advisoryOption,
            reportOption,
        };
        command.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (_, _) => await WarningReports.Write(
                parseResult.GetRequiredValue(toolOption),
                parseResult.GetRequiredValue(outcomeOption),
                parseResult.GetValue(advisoryOption),
                Path.GetFullPath(parseResult.GetRequiredValue(reportOption), workingDirectory),
                ct).ConfigureAwait(false),
            ct).ConfigureAwait(false));
        return command;
    }

    private static Command CreateWarningSummary(string workingDirectory)
    {
        var reportOption = new Option<string[]>("--report")
        {
            Description = "Warning report JSON file of one tool, such as the one verify-restore-warnings --report writes. Repeat for several tools.",
            HelpName = "path",
            Required = true,
            AllowMultipleArgumentsPerToken = false,
        };
        var summaryOption = PathOption("--summary", "GitHub Actions step summary file that receives the table. Appended to; standard output without it.", "path");
        var command = new Command(
            "warning-summary",
            "Render the warning reports of several CI tools as one table of blocking, advisory, and accepted totals, with the blocking findings.")
        {
            reportOption,
            summaryOption,
        };
        command.SetAction(async (parseResult, ct) => await Execute(
            parseResult,
            async (output, _) => await WarningReports.Summarize(
                [.. parseResult.GetRequiredValue(reportOption).Select(path => Path.GetFullPath(path, workingDirectory))],
                parseResult.GetValue(summaryOption) is { } summary ? new GitHubActionsStepSummary(Path.GetFullPath(summary, workingDirectory)) : null,
                output,
                ct).ConfigureAwait(false),
            ct).ConfigureAwait(false));
        return command;
    }

    private static Option<string> CreateConfigurationOption(string? defaultValue)
    {
        var option = new Option<string>("--configuration")
        {
            Description = defaultValue is null ? "Build configuration. Defaults to the project's own." : "Build configuration.",
            HelpName = "name",
        };
        if (defaultValue is not null)
        {
            option.DefaultValueFactory = _ => defaultValue;
        }

        // WHY: The value reaches dotnet as -c <name> or -p:Configuration=<name>, so it cannot carry an option or another property.
        option.Validators.Add(static result =>
        {
            if (!ConfigurationName().IsMatch(result.GetValueOrDefault<string>() ?? string.Empty))
            {
                result.AddError("--configuration requires a configuration name: letters, digits, '_', '.', and '-', starting with a letter.");
            }
        });
        return option;
    }

    /// <summary>Creates the <c>--root</c> option, which defaults to the current directory.</summary>
    public static RootOption CreateRootOption(string workingDirectory) => new(workingDirectory, "Repository root. Defaults to the current directory.");

    private static Option<string> CreateSelectionOption()
    {
        var option = PathOption("--selection", "Validation plan directory, relative to the root.", "directory");
        option.DefaultValueFactory = static _ => "TestResults/selection";
        return option;
    }

    /// <summary>Creates a path option that refuses an empty value.</summary>
    public static Option<string> PathOption(string name, string description, string helpName)
    {
        var option = new Option<string>(name) { Description = description, HelpName = helpName };

        // WHY: An empty path resolves to the current directory or the root, which a missing shell variable should not select.
        option.Validators.Add(static result =>
        {
            if (string.IsNullOrWhiteSpace(result.GetValueOrDefault<string>()))
            {
                result.AddError($"{result.Option.Name} requires a path.");
            }
        });
        return option;
    }

    /// <summary>Runs a command action with the output and error writers, and turns its expected failures into the failure exit code.</summary>
    /// <exception cref="OperationCanceledException">The command was cancelled.</exception>
    public static async Task<int> Execute(ParseResult parseResult, Func<TextWriter, TextWriter, Task> action, CancellationToken ct)
    {
        var error = parseResult.InvocationConfiguration.Error;
        try
        {
            await action(parseResult.InvocationConfiguration.Output, error).ConfigureAwait(false);
            return 0;
        }
        catch (Exception exception) when (ct.IsCancellationRequested)
        {
            // WHY: Ctrl+C and SIGTERM sent to the process group also stop the running git or dotnet process, which can fail
            // before the token is observed. System.CommandLine exits 1 without output for a cancellation.
            throw new OperationCanceledException("The command was canceled.", exception, ct);
        }
        catch (Exception exception) when (exception is ArgumentException
            or IOException
            or InvalidOperationException
            or XmlException
            or JsonException
            or KeyNotFoundException
            or InvalidDataException
            or UnauthorizedAccessException
            or TimeoutException
            or HttpRequestException)
        {
            // WHY: Messages carry text from files, processes, and the network. Each line is escaped on its own, so process
            // output keeps its lines; messages escape the pin, global.json, and release values they embed, so such a
            // value cannot start a line.
            foreach (var line in ControlCharacters.EscapeLines(exception.Message))
            {
                await error.WriteLineAsync(line.AsMemory(), CancellationToken.None).ConfigureAwait(false);
            }

            return FailureExitCode;
        }
    }

    [GeneratedRegex(@"\A[A-Za-z][A-Za-z0-9_.-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex ConfigurationName();

    // A SemVer 2.0 version without build metadata, as NuGet package versions and consumer pins spell it.
    [GeneratedRegex(
        @"\A(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)(?:-(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*))*)?\z",
        RegexOptions.CultureInvariant)]
    internal static partial Regex PackageVersion();

    // One invariant-culture parse, so the range check and the value the command uses can never disagree.
    private static int ParseWholeNumber(ArgumentResult result, int minimum, int maximum, string rangeError, int fallback)
    {
        var option = result.Parent is OptionResult optionResult ? optionResult.Option.Name : "The option";
        if (result.Tokens is not [.., var token])
        {
            result.AddError($"{option} requires a whole number.");
            return fallback;
        }

        if (!int.TryParse(token.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
        {
            result.AddError($"{option} requires a whole number: '{token.Value}'.");
            return fallback;
        }

        if (value < minimum || value > maximum)
        {
            result.AddError(rangeError);
            return fallback;
        }

        return value;
    }
}
