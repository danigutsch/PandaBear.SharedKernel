using System.Text.RegularExpressions;
using System.Xml.Linq;
using SharedKernel.CI.Tool.Tests.Conventions;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Guards the text of the GitHub workflow files against changes that would break the CI contract.</summary>
[TestScope(TestScope.Architecture)]
public sealed class WorkflowContractTests
{
    [Fact]
    public void Documentation_only_validation_builds_only_the_documentation_and_repository_tools()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var caller = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));
        var reusable = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci-reusable.yml"));

        // Act
        var quality = WorkflowJobs.Read(caller, "repository-quality");
        var contracts = WorkflowJobs.Read(caller, "contract-tests");

        // Assert
        foreach (var job in new[] { "build", "format" })
        {
            WorkflowJobs.Read(reusable, job).ShouldContain("    if: inputs.build-required == 'true'\n", StringComparison.Ordinal);
        }

        WorkflowJobs.Read(reusable, "tests").ShouldContain("    if: inputs.build-required == 'true' && inputs.matrix != '[]'\n", StringComparison.Ordinal);
        contracts.ShouldContain("    needs: selection\n    if: needs.selection.outputs.build_required == 'true'\n", StringComparison.Ordinal);
        quality.ShouldNotContain("needs:", StringComparison.Ordinal, "The documentation checks wait for no other job.");
        quality.ShouldNotContain("dotnet restore", StringComparison.Ordinal);
        quality.ShouldNotContain("dotnet test", StringComparison.Ordinal);
        quality.ShouldNotContain("dotnet format", StringComparison.Ordinal);
        quality.ShouldContain("project: tools/SharedKernel.Documentation.Tool", StringComparison.Ordinal);
        quality.ShouldContain("project: tools/SharedKernel.RepoConfig.Tool", StringComparison.Ordinal);
        quality.ShouldContain("-- verify --config docs/architecture/generated-diagrams.json\n", StringComparison.Ordinal);
    }

    [Fact]
    public void A_slice_runner_is_used_only_when_the_caller_lists_it_in_a_JSON_array()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var reusable = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci-reusable.yml"));
        const string Listed = "startsWith(inputs.slice-runners, '[') && contains(fromJSON(inputs.slice-runners), matrix.runner)";

        // Act
        var test = WorkflowJobs.Read(reusable, "tests");

        // Assert
        test.ShouldContain(
            "    runs-on: ${{ " + Listed + " && matrix.runner || inputs.runner || 'ubuntu-latest' }}\n",
            StringComparison.Ordinal,
            "contains() on a JSON string is a substring match, so a list that is not an array must allow no runner.");
        test.ShouldContain("        if: matrix.runner && !(" + Listed + ")\n", StringComparison.Ordinal);
        var refusal = test.IndexOf("Refuse a slice runner", StringComparison.Ordinal);
        refusal.ShouldBeGreaterThanOrEqualTo(0);
        refusal.ShouldBeLessThan(test.IndexOf("actions/checkout", StringComparison.Ordinal));
    }

    [Fact]
    public void Selective_formatting_uses_the_selection_artifact_and_rechecks_the_checkout()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var reusable = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci-reusable.yml"));

        // Act
        var format = WorkflowJobs.Read(reusable, "format");

        // Assert
        format.ShouldContain("          fetch-depth: 0\n", StringComparison.Ordinal);
        format.ShouldContain("          name: selection-and-reasons\n          path: TestResults/selection\n", StringComparison.Ordinal);
        format.ShouldContain(
            "          if [[ \"$FULL_VALIDATION\" == false ]]; then\n"
                + "            dotnet \"$RUNNER_TEMP/sharedkernel-ci-tool/SharedKernel.CI.Tool.dll\" verify-format\n",
            StringComparison.Ordinal);
        format.ShouldContain("            dotnet format \"$solution\" --verify-no-changes --no-restore\n", StringComparison.Ordinal);
        format.ShouldNotContain(
            "dotnet build", StringComparison.Ordinal, "The formatter loads projects in Debug, so a Release build gives it no analyzer assembly and only costs time.");
    }

    [Fact]
    public void Source_build_builds_each_source_runnable_tool_from_the_src_and_tools_cone_and_runs_it_from_outside()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));
        var buildProperties = XDocument.Load(Path.Combine(root, "Directory.Build.props"));

        // Act
        var job = WorkflowJobs.Read(workflow, "source-build");
        var checkouts = workflow.Split('\n')
            .Select(static line => line.Trim())
            .Where(static line => line.StartsWith("- uses: actions/checkout@", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var lockedRestoreConditions = buildProperties.Descendants("PropertyGroup")
            .Where(static group => group.Elements("RestoreLockedMode").Any(static mode => mode.Value == "true"))
            .Select(static group => (string?)group.Attribute("Condition") ?? string.Empty)
            .ToArray();

        // Assert
        var checkout = checkouts.ShouldHaveSingleItem();
        job.ShouldContain("    needs: selection\n    if: needs.selection.outputs.build_required == 'true'\n", StringComparison.Ordinal);
        job.ShouldContain("        os: [ubuntu-latest, windows-latest]\n        tool: [SharedKernel.CI.Tool, SharedKernel.RepoConfig.Tool]\n", StringComparison.Ordinal);
        job.ShouldContain(
            "      " + checkout + "\n        with:\n          path: source-build\n          persist-credentials: false\n"
                + "          sparse-checkout: |\n            src\n            tools\n          sparse-checkout-cone-mode: true\n      - uses:",
            StringComparison.Ordinal);
        job.ShouldContain("          global-json-file: source-build/global.json\n", StringComparison.Ordinal);
        job.ShouldNotContain("./.github/actions/", StringComparison.Ordinal, "The sparse checkout has no .github folder, so a local action cannot run.");
        job.ShouldContain(
            "        working-directory: source-build\n        shell: bash\n        env:\n          TOOL: ${{ matrix.tool }}\n"
                + "        run: dotnet build \"tools/$TOOL\" -c Release\n",
            StringComparison.Ordinal);
        job.ShouldContain(
            "      - name: Run the tool from outside its checkout\n        shell: bash\n        env:\n          TOOL: ${{ matrix.tool }}\n"
                + "        run: dotnet run --project \"source-build/tools/$TOOL\" -c Release --no-build -- --help\n",
            StringComparison.Ordinal);
        lockedRestoreConditions.ShouldContain(
            static condition => condition.Contains("'$(GITHUB_ACTIONS)' == 'true'", StringComparison.Ordinal),
            "The build step restores in locked mode because GitHub Actions sets GITHUB_ACTIONS.");
    }

    [Fact]
    public void Selection_feeds_one_test_job_per_slice_with_selected_test_projects()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var caller = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));
        var reusable = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci-reusable.yml"));
        var selecting = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci-selection-reusable.yml"));

        // Act
        var selection = WorkflowJobs.Read(selecting, "selection");
        var validate = WorkflowJobs.Read(caller, "validate");
        var tests = WorkflowJobs.Read(reusable, "tests");

        // Assert
        selection.ShouldContain(
            "      build_required: ${{ steps.selection.outputs.build_required }}\n"
                + "      full_validation: ${{ steps.selection.outputs.full_validation }}\n"
                + "      matrix: ${{ steps.selection.outputs.matrix }}\n",
            StringComparison.Ordinal);
        WorkflowJobs.Read(caller, "selection").ShouldContain("    uses: ./.github/workflows/ci-selection-reusable.yml\n", StringComparison.Ordinal);
        validate.ShouldContain("    needs: selection\n    uses: ./.github/workflows/ci-reusable.yml\n", StringComparison.Ordinal);
        validate.ShouldContain(
            "      build-required: ${{ needs.selection.outputs.build_required }}\n"
                + "      full-validation: ${{ needs.selection.outputs.full_validation }}\n"
                + "      matrix: ${{ needs.selection.outputs.matrix }}\n",
            StringComparison.Ordinal);
        tests.ShouldContain("        include: ${{ fromJSON(inputs.matrix) }}\n", StringComparison.Ordinal);
        tests.ShouldContain("          SLICE: ${{ matrix.slice }}\n", StringComparison.Ordinal);
        tests.ShouldContain(
            "dotnet \"$RUNNER_TEMP/sharedkernel-ci-tool/SharedKernel.CI.Tool.dll\" run --slice \"$SLICE\" --shard \"$SHARD\" --coverage"
                + " --install-playwright --github-summary \"$GITHUB_STEP_SUMMARY\" \"${args[@]}\"\n",
            StringComparison.Ordinal);
        tests.ShouldContain("          name: validation-${{ matrix.id }}-evidence\n          path: TestResults/selection/execution-${{ matrix.id }}/**\n", StringComparison.Ordinal);
    }

    [Fact]
    public void Coverage_gate_verifies_the_changed_code_of_pull_requests_and_the_summary_requires_it()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var caller = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));
        var reusable = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci-reusable.yml"));

        // Act
        var build = WorkflowJobs.Read(reusable, "build");
        var gate = WorkflowJobs.Read(reusable, "coverage");
        var result = WorkflowJobs.Read(reusable, "result");
        var summary = WorkflowJobs.Read(caller, "validation-summary");

        // Assert
        build.ShouldContain("dotnet \"$RUNNER_TEMP/sharedkernel-ci-tool/SharedKernel.CI.Tool.dll\" coverage record-symbols\n", StringComparison.Ordinal);
        build.ShouldContain("          name: build-symbol-evidence\n", StringComparison.Ordinal);
        gate.ShouldContain(
            "    needs: [tests, build]\n"
                + "    if: ${{ (github.event_name == 'pull_request' || github.event_name == 'merge_group') && needs.tests.result == 'success' && needs.build.result == 'success' }}\n",
            StringComparison.Ordinal);
        gate.ShouldNotContain("dotnet build", StringComparison.Ordinal, "The gate reads the symbols that the build job recorded.");
        gate.ShouldContain("          name: build-symbol-evidence\n          path: .\n", StringComparison.Ordinal);
        gate.ShouldContain("          pattern: validation-*-evidence\n", StringComparison.Ordinal);
        gate.ShouldContain(
            "          BASE_SHA: ${{ inputs.base-sha }}\n"
                + "        shell: bash\n"
                + "        run: dotnet \"$RUNNER_TEMP/sharedkernel-ci-tool/SharedKernel.CI.Tool.dll\" coverage verify --report artifacts"
                + " --base \"$BASE_SHA\" --symbols TestResults/symbol-evidence.json\n",
            StringComparison.Ordinal);
        reusable.ShouldNotContain(
            "pull_request.base.sha",
            StringComparison.Ordinal,
            "The base commit of the event can be older than the merge, so the comparison would include changes that are already on main.");
        result.ShouldContain("    needs: [tests, build, metrics, format, coverage]\n    if: always()\n", StringComparison.Ordinal);
        result.ShouldContain(
            "          if [[ \"$EVENT_NAME\" == pull_request || \"$EVENT_NAME\" == merge_group ]]; then\n"
                + "            test \"$COVERAGE_RESULT\" = success\n",
            StringComparison.Ordinal);
        summary.ShouldContain("            test \"$VALIDATE_RESULT\" = success || exit 1\n", StringComparison.Ordinal);
    }

    [Fact]
    public void Every_build_checks_governed_literals_after_compiling_the_required_projects()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var caller = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));
        var reusable = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci-reusable.yml"));
        var script = File.ReadAllText(Path.Combine(root, ".github", "ci", "post-build.sh"));

        // Act
        var build = WorkflowJobs.Read(reusable, "build");

        // Assert
        WorkflowJobs.Read(caller, "validate").ShouldContain("      post-build-script: .github/ci/post-build.sh\n", StringComparison.Ordinal);
        script.ShouldContain(
            "dotnet test --project tests/SharedKernel.Style.Analyzers.Tests.Unit/SharedKernel.Style.Analyzers.Tests.Unit.csproj -c Release --no-build --no-restore --explicit only\n",
            StringComparison.Ordinal);
        var postBuild = build.IndexOf("run: bash \"$POST_BUILD_SCRIPT\"", StringComparison.Ordinal);
        build.IndexOf("target=TestResults/selection/quality.build.slnf", StringComparison.Ordinal).ShouldBeInRange(0, postBuild - 1);
        build.IndexOf("dotnet build \"$target\" -c Release --no-restore", StringComparison.Ordinal).ShouldBeInRange(0, postBuild - 1);
    }

    [Fact]
    public void Every_build_checks_the_target_framework_policy()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();

        // Act
        var script = File.ReadAllText(Path.Combine(root, ".github", "ci", "post-build.sh"));

        // Assert
        script.ShouldContain(
            "\ndotnet run --project tools/SharedKernel.RepoConfig.Tool -c Release --no-build --no-restore -- verify-target-frameworks\n",
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_job_of_its_own_enforces_the_production_metrics_policy_on_a_build_without_analyzers()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var caller = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));
        var reusable = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci-reusable.yml"));
        var script = File.ReadAllText(Path.Combine(root, ".github", "ci", "code-metrics.sh"));

        // Act
        var metrics = WorkflowJobs.Read(reusable, "metrics");

        // Assert
        WorkflowJobs.Read(caller, "validate").ShouldContain("      metrics-script: .github/ci/code-metrics.sh\n", StringComparison.Ordinal);
        metrics.ShouldContain(
            "          dotnet build \"$target\" -c Release --no-restore -p:RunAnalyzers=false\n",
            StringComparison.Ordinal,
            "The scan needs compiled projects only; the build job reports the diagnostics.");
        metrics.ShouldNotContain("needs:", StringComparison.Ordinal, "The scan runs beside the build, not after it.");
        WorkflowJobs.Read(reusable, "result").ShouldContain(
            "          if [[ -n \"$METRICS_SCRIPT\" ]]; then\n            test \"$METRICS_RESULT\" = success\n          fi\n",
            StringComparison.Ordinal,
            "A failed scan fails the workflow.");
        script.ShouldContain("git ls-files 'src/**/*.csproj' 'tools/**/*.csproj'", StringComparison.Ordinal);
        script.ShouldContain(".buildProjects[] | select(startswith(\"src/\") or startswith(\"tools/\"))", StringComparison.Ordinal);
        script.ShouldContain("-- scan \"$inventory\" .config/code-metrics/targets.json .config/code-metrics/allowances TestResults/code-metrics", StringComparison.Ordinal);
        metrics.ShouldContain("          name: production-code-metrics\n          path: TestResults/code-metrics/\n", StringComparison.Ordinal);
    }

    [Fact]
    public void The_build_restores_the_whole_solution_before_a_selective_build_and_lock_checks()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var reusable = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci-reusable.yml"));
        var script = File.ReadAllText(Path.Combine(root, ".github", "ci", "post-build.sh"));

        // Act
        var build = WorkflowJobs.Read(reusable, "build");

        // Assert
        script.ShouldContain(
            "dotnet run --project tools/SharedKernel.Versioning.Tool -c Release --no-build --no-restore -- verify-lock-coverage\n",
            StringComparison.Ordinal,
            "A whole-solution restore creates obj/project.assets.json for every lock-free library.");
        build.ShouldContain(
            "          dotnet restore \"$solution\" --locked-mode 2>&1 | tee TestResults/restore.log\n"
                + "          dotnet build \"$target\" -c Release --no-restore\n",
            StringComparison.Ordinal);
        var lockedRestore = build.IndexOf("dotnet restore \"$solution\" --locked-mode", StringComparison.Ordinal);
        build.IndexOf("path: TestResults/selection", StringComparison.Ordinal).ShouldBeInRange(0, lockedRestore - 1);
        lockedRestore.ShouldBeLessThan(build.IndexOf("run: bash \"$POST_BUILD_SCRIPT\"", StringComparison.Ordinal));
    }

    [Fact]
    public void Validation_summary_requires_the_source_build_whenever_a_build_is_required()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));

        // Act
        var summary = WorkflowJobs.Read(workflow, "validation-summary");
        var needs = summary.Split('\n')
            .Select(static line => line.Trim())
            .ShouldHaveSingleItem(static line => line.StartsWith("needs: [", StringComparison.Ordinal))["needs: [".Length..^1]
            .Split(", ");

        // Assert
        needs.ShouldContain("source-build");
        needs.ShouldContain("validate");
        needs.ShouldContain("contract-tests");
        summary.ShouldContain("          SOURCE_BUILD_RESULT: ${{ needs.source-build.result }}\n", StringComparison.Ordinal);
        summary.ShouldContain(
            "            test \"$VALIDATE_RESULT\" = success || exit 1\n"
                + "            test \"$CONTRACT_RESULT\" = success || exit 1\n"
                + "            test \"$SOURCE_BUILD_RESULT\" = success || exit 1\n",
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tools/SharedKernel.CI.Tool", "stage-candidate")]
    [InlineData("tools/SharedKernel.Versioning.Tool", "calculate")]
    [InlineData("tools/SharedKernel.Versioning.Tool", "create-candidate")]
    [InlineData("tools/SharedKernel.Versioning.Tool", "consume-candidate")]
    [InlineData("tools/SharedKernel.Documentation.Tool", "verify")]
    public void Active_ci_delegates_repository_operations_to_existing_dotnet_tools(string project, string command)
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();

        // Act
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"))
            .Replace("\\\n", string.Empty, StringComparison.Ordinal);
        var commands = workflow.Split('\n').Select(static line => string.Join(' ', line.Trim()
            .Replace("run: ", string.Empty, StringComparison.Ordinal).Split(' ', StringSplitOptions.RemoveEmptyEntries)));

        // Assert
        commands.ShouldContain(line => line.StartsWith("dotnet run --project " + project + " ", StringComparison.Ordinal)
            && line.Contains("-- " + command, StringComparison.Ordinal));
    }

    [Fact]
    public void Reusable_workflows_take_no_secrets_declare_job_permissions_and_keep_inputs_out_of_scripts()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var files = Directory.GetFiles(Path.Combine(root, ".github", "workflows"), "*-reusable.yml");

        // Act
        string[] violations = [.. files.SelectMany(ReusableWorkflowRules.Check)];

        // Assert
        files.ShouldNotBeEmpty();
        violations.ShouldBeEmpty();
    }

    [Fact]
    public void Marking_a_draft_ready_starts_no_workflow_run()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var files = Directory.GetFiles(Path.Combine(root, ".github", "workflows"), "*.yml")
            .Append(Path.Combine(root, "docs", "ci", "reusable-workflows.md"));

        // Act
        var triggered = files
            .Where(static file => File.ReadLines(file).Any(static line => line.TrimStart().StartsWith("types:", StringComparison.Ordinal) && line.Contains("ready_for_review", StringComparison.Ordinal)))
            .Select(Path.GetFileName)
            .ToArray();

        // Assert
        triggered.ShouldBeEmpty("Marking a draft ready changes no commit, and the results already reported for the head commit still count.");
    }

    [Fact]
    public void Pull_request_metadata_reaches_the_ci_tool_only_through_the_event_file()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "pr-metadata-reusable.yml"));
        var caller = File.ReadAllText(Path.Combine(root, ".github", "workflows", "pr-metadata.yml"));

        // Act
        var job = WorkflowJobs.Read(workflow, "metadata");

        // Assert
        job.ShouldContain(
            "        run: dotnet run --project tools/SharedKernel.CI.Tool -c Release --no-build --no-restore -- verify-commit-message --event \"$GITHUB_EVENT_PATH\"\n",
            StringComparison.Ordinal);
        caller.ShouldContain("    uses: ./.github/workflows/pr-metadata-reusable.yml\n", StringComparison.Ordinal);
        caller.ShouldNotContain("secrets:", StringComparison.Ordinal);
        workflow.ShouldNotContain("github.event.pull_request.title", StringComparison.Ordinal);
        workflow.ShouldNotContain("github.event.pull_request.body", StringComparison.Ordinal);
    }

    [Fact]
    public void Prerelease_pruning_runs_only_on_dispatch_previews_by_default_and_grants_write_only_to_its_job()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "prune-prereleases.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);

        // Act
        var trigger = workflow[workflow.IndexOf("\non:\n", StringComparison.Ordinal)..workflow.IndexOf("\npermissions:", StringComparison.Ordinal)];
        var job = WorkflowJobs.Read(workflow, "prune");
        var script = job[job.IndexOf("        run: |\n", StringComparison.Ordinal)..];

        // Assert
        trigger.ShouldStartWith("\non:\n  workflow_dispatch:\n", StringComparison.Ordinal);
        trigger.Split('\n').Count(static line => line.StartsWith("  ", StringComparison.Ordinal) && !line.StartsWith("   ", StringComparison.Ordinal))
            .ShouldBe(1, "workflow_dispatch is the only trigger.");
        workflow.ShouldContain("\n        type: boolean\n        default: false\n", StringComparison.Ordinal);
        workflow.ShouldContain("\npermissions: {}\n", StringComparison.Ordinal);
        job.ShouldContain("\n    permissions:\n      contents: write\n    steps:", StringComparison.Ordinal);
        job.Split("GH_TOKEN").Length.ShouldBe(2, "Only the pruning step receives a token.");
        job.ShouldContain("persist-credentials: false", StringComparison.Ordinal);
        script.ShouldNotContain("${{", StringComparison.Ordinal);
        script.ShouldContain("if [[ \"$APPLY\" == true ]]; then\n            args+=(--force)\n", StringComparison.Ordinal);
    }

    [Fact]
    public void Cancelled_duplicates_are_rerun_from_the_default_branch_with_the_least_permissions()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflows = Path.Combine(root, ".github", "workflows");
        var caller = File.ReadAllText(Path.Combine(workflows, "rerun-cancelled.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);
        var reusable = File.ReadAllText(Path.Combine(workflows, "rerun-cancelled-reusable.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);
        const string permissions = "\n    permissions:\n      actions: write\n      contents: read\n      pull-requests: read\n";

        // Act
        var callerJob = WorkflowJobs.Read(caller, "rerun");
        var job = WorkflowJobs.Read(reusable, "rerun");
        var checkouts = job.Split("uses: actions/checkout@").Length - 1;
        var script = job[job.IndexOf("        run: dotnet run ", StringComparison.Ordinal)..].TrimEnd();

        // Assert
        caller.ShouldContain(
            "\non:\n  workflow_run:\n    workflows: [PR Metadata, SharedKernel validation]\n    types: [completed]\npermissions: {}\njobs:\n", StringComparison.Ordinal);
        File.ReadAllText(Path.Combine(workflows, "pr-metadata.yml")).ShouldStartWith("name: PR Metadata\n", StringComparison.Ordinal, "The trigger names the workflow.");
        File.ReadAllText(Path.Combine(workflows, "ci.yml")).ShouldStartWith("name: SharedKernel validation\n", StringComparison.Ordinal, "The trigger names the workflow.");
        callerJob.ShouldContain(permissions + "    uses: ./.github/workflows/rerun-cancelled-reusable.yml\n", StringComparison.Ordinal);
        job.ShouldContain(permissions + "    steps:\n", StringComparison.Ordinal);
        job.ShouldContain(
            "    if: >-\n      github.event_name == 'workflow_run' &&\n      github.event.workflow_run.event == 'pull_request' &&\n"
                + "      github.event.workflow_run.conclusion == 'cancelled' &&\n      github.event.workflow_run.head_repository.full_name == github.repository\n",
            StringComparison.Ordinal);
        checkouts.ShouldBe(1, "The job checks out the tool source and nothing else.");
        job.ShouldContain(
            "          repository: ${{ inputs.source-repository || github.repository }}\n          ref: ${{ inputs.source-ref || github.sha }}\n",
            StringComparison.Ordinal,
            "In a workflow_run event github.sha is the last commit of the default branch.");
        reusable.ShouldNotContain("workflow_run.head_sha", StringComparison.Ordinal, "The code of a pull request never reaches a job that may write.");
        reusable.ShouldNotContain("workflow_run.head_branch", StringComparison.Ordinal);
        reusable.ShouldNotContain("download-artifact", StringComparison.Ordinal);
        job.Split("GH_TOKEN").Length.ShouldBe(2, "Only the step that reruns receives a token.");
        script.ShouldBe(
            "        run: dotnet run --project tools/SharedKernel.CI.Tool -c Release --no-build --no-restore"
                + " -- rerun-cancelled-run --repository \"$GITHUB_REPOSITORY\" --run \"$RUN_ID\"");
    }

    [Fact]
    public void The_rerun_label_reruns_the_pull_request_runs_with_the_least_permissions()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflows = Path.Combine(root, ".github", "workflows");
        var caller = File.ReadAllText(Path.Combine(workflows, "ci-rerun.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);
        var reusable = File.ReadAllText(Path.Combine(workflows, "ci-rerun-reusable.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);
        const string permissions = "\n    permissions:\n      actions: write\n      contents: read\n";

        // Act
        var callerJob = WorkflowJobs.Read(caller, "rerun");
        var job = WorkflowJobs.Read(reusable, "rerun");
        var checkouts = job.Split("uses: actions/checkout@").Length - 1;
        var script = job[job.IndexOf("        run: |\n          args=()\n", StringComparison.Ordinal)..].TrimEnd();

        // Assert
        caller.ShouldContain("\non:\n  pull_request:\n    types: [labeled]\npermissions: {}\njobs:\n", StringComparison.Ordinal);
        callerJob.ShouldContain(
            permissions + "    uses: ./.github/workflows/ci-rerun-reusable.yml\n    with:\n      workflows: |\n        PR Metadata\n        SharedKernel validation\n",
            StringComparison.Ordinal);
        File.ReadAllText(Path.Combine(workflows, "pr-metadata.yml")).ShouldStartWith("name: PR Metadata\n", StringComparison.Ordinal, "The caller names the workflow.");
        File.ReadAllText(Path.Combine(workflows, "ci.yml")).ShouldStartWith("name: SharedKernel validation\n", StringComparison.Ordinal, "The caller names the workflow.");
        job.ShouldContain(permissions + "    steps:\n", StringComparison.Ordinal);
        job.ShouldContain(
            "    if: >-\n      github.event_name == 'pull_request' &&\n      github.event.action == 'labeled' &&\n"
                + "      github.event.label.name == 'ci:rerun' &&\n      github.event.pull_request.head.repo.full_name == github.repository\n",
            StringComparison.Ordinal);
        reusable.ShouldNotContain("pull_request_target", StringComparison.Ordinal, "A pull request of a fork gets a read-only token.");
        checkouts.ShouldBe(1, "The job checks out the tool source and nothing else.");
        job.ShouldContain(
            "          ref: ${{ inputs.source-ref || github.event.pull_request.base.sha }}\n",
            StringComparison.Ordinal,
            "The token never reaches a tool built from the code or the dependencies of the pull request.");
        job.Split("GH_TOKEN").Length.ShouldBe(2, "Only the step that reruns receives a token.");
        script.ShouldNotContain("${{", StringComparison.Ordinal);
        script.ShouldEndWith(
            "          done <<< \"$WORKFLOWS\"\n          dotnet run --project tools/SharedKernel.CI.Tool -c Release --no-build --no-restore"
                + " -- rerun-pull-request-runs --repository \"$GITHUB_REPOSITORY\" --sha \"$HEAD_SHA\" \"${args[@]}\"",
            StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_rerun_workflow_starts_on_a_label()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var files = Directory.GetFiles(Path.Combine(root, ".github", "workflows"), "*.yml")
            .Append(Path.Combine(root, "docs", "ci", "reusable-workflows.md"));

        // Act
        var triggered = files
            .Where(static file => File.ReadLines(file).Any(static line =>
                line.TrimStart().StartsWith("types:", StringComparison.Ordinal)
                && line.Contains("labeled", StringComparison.Ordinal)
                && line.Trim() != "types: [labeled]"))
            .Select(Path.GetFileName)
            .ToArray();
        var labelOnly = files
            .Where(static file => File.ReadLines(file).Any(static line => line.Trim() == "types: [labeled]"))
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal)
            .ToArray();

        // Assert
        triggered.ShouldBeEmpty("A run that a label starts and skips becomes the newest run of its workflow on the commit, and its required checks stay expected.");
        labelOnly.ShouldBe(["ci-rerun.yml", "reusable-workflows.md"]);
    }

    [Fact]
    public void Candidate_source_verification_runs_only_for_the_canonical_main_push()
    {
        // Arrange
        const string command = "verify-candidate-source-link";
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));

        // Act
        var candidate = WorkflowJobs.Read(workflow, "candidate");
        var steps = candidate.Split("\n      - ", StringSplitOptions.None);
        var pack = steps.ShouldHaveSingleItem(
            static step => step.Contains("-- create-candidate ", StringComparison.Ordinal));
        var verification = steps.ShouldHaveSingleItem(
            step => step.Contains(command, StringComparison.Ordinal));
        var condition = verification.Split('\n')
            .Select(static line => line.TrimStart())
            .ShouldHaveSingleItem(static line => line.StartsWith("if: ", StringComparison.Ordinal));
        var predicates = condition["if: ".Length..]
            .Replace("${{", string.Empty, StringComparison.Ordinal)
            .Replace("}}", string.Empty, StringComparison.Ordinal)
            .Split("&&", StringSplitOptions.TrimEntries)
            .Order(StringComparer.Ordinal)
            .ToArray();

        // Assert
        workflow.Split(command, StringSplitOptions.None).Length.ShouldBe(2);
        pack.ShouldContain(
            "RECORD_SYMBOLS: " + condition["if: ".Length..], StringComparison.Ordinal);
        predicates.ShouldBe([
            "github.event_name == 'push'",
            "github.ref == 'refs/heads/main'",
            "github.repository == 'danigutsch/PandaBear.SharedKernel'"]);
    }

    [Fact]
    public void Candidate_source_verification_runs_after_pack_and_before_retaining_archives()
    {
        // Arrange
        const string packCommand = "-- create-candidate --version \"$PACKAGE_VERSION\"";
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));

        // Act
        var candidate = WorkflowJobs.Read(workflow, "candidate");
        var steps = candidate.Split("\n      - ", StringSplitOptions.None);
        var verification = steps.ShouldHaveSingleItem(static step =>
            step.Contains("verify-candidate-source-link", StringComparison.Ordinal));
        var packPosition = candidate.IndexOf(packCommand, StringComparison.Ordinal);
        var inventoryPosition = candidate.IndexOf("test -s \"$candidate_directory/symbols.sha256\"", StringComparison.Ordinal);
        var verificationPosition = candidate.IndexOf("verify-candidate-source-link", StringComparison.Ordinal);
        var retainPosition = candidate.IndexOf("name: Retain candidate artifacts", StringComparison.Ordinal);

        // Assert
        candidate.ShouldContain("if [[ \"$RECORD_SYMBOLS\" == true ]]; then\n", StringComparison.Ordinal);
        candidate.ShouldContain(packCommand + " --record-symbols\n", StringComparison.Ordinal);
        candidate.ShouldContain(packCommand + "\n", StringComparison.Ordinal);
        verification.ShouldContain("--symbols \"$candidate_directory/symbols.sha256\"", StringComparison.Ordinal);
        verification.ShouldNotContain("sha256sum", StringComparison.Ordinal);
        packPosition.ShouldBeGreaterThan(-1);
        inventoryPosition.ShouldBeGreaterThan(packPosition);
        verificationPosition.ShouldBeGreaterThan(inventoryPosition);
        retainPosition.ShouldBeGreaterThan(verificationPosition);
    }

    [Fact]
    public void Candidate_artifact_retains_exact_version_source_evidence_and_requires_success()
    {
        // Arrange
        const string artifactRoot = "artifacts/api-compat/packages/${{ steps.version.outputs.package_version }}/";
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));

        // Act
        var candidate = WorkflowJobs.Read(workflow, "candidate");
        var steps = candidate.Split("\n      - ", StringSplitOptions.None);
        var retention = steps.ShouldHaveSingleItem(
            static step => step.Contains("name: candidate-packages\n", StringComparison.Ordinal));

        // Assert
        retention.ShouldContain($"            {artifactRoot}symbols.sha256\n", StringComparison.Ordinal);
        retention.ShouldContain($"            {artifactRoot}source-link-report.json\n", StringComparison.Ordinal);
        retention.ShouldContain("          if-no-files-found: error\n", StringComparison.Ordinal);
        retention.ShouldNotContain("        if:", StringComparison.Ordinal);
        candidate.ShouldNotContain("continue-on-error:", StringComparison.Ordinal);
        candidate.ShouldNotContain("|| true", StringComparison.Ordinal);
        candidate.ShouldNotContain("set +e", StringComparison.Ordinal);
    }

    [Fact]
    public void The_candidate_packs_the_native_backup_worker_that_windows_built_under_its_condition()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));

        // Act
        var worker = WorkflowJobs.Read(workflow, "backup-worker");
        var candidate = WorkflowJobs.Read(workflow, "candidate");
        var condition = candidate[candidate.IndexOf("    if: >-\n", StringComparison.Ordinal)..candidate.IndexOf("    runs-on:", StringComparison.Ordinal)];

        // Assert
        worker.ShouldContain(condition, StringComparison.Ordinal, "The candidate needs the worker, so both jobs run or neither does.");
        worker.ShouldContain("runs-on: windows-latest", StringComparison.Ordinal);
        worker.ShouldContain("-r win-x64 -p:PublishProfile=Native", StringComparison.Ordinal);
        candidate.ShouldContain("    needs:\n      - selection\n      - backup-worker\n", StringComparison.Ordinal);
        candidate.ShouldContain("BackupWorkerDirectory: ${{ github.workspace }}/artifacts/backup-worker", StringComparison.Ordinal);
    }

    [Fact]
    public void Candidate_tools_are_packed_beside_the_candidate_under_its_condition_and_version()
    {
        // Arrange
        const string calculate = "-- calculate --version-kind prerelease --run-number \"$VERSION_RUN\" --github-output \"$GITHUB_OUTPUT\"";
        const string versionRun = "          VERSION_RUN: ${{ github.run_number }}.${{ github.run_attempt }}\n";
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));

        // Act
        var candidate = WorkflowJobs.Read(workflow, "candidate");
        var tools = WorkflowJobs.Read(workflow, "candidate-tools");
        var condition = candidate[candidate.IndexOf("    if: >-\n", StringComparison.Ordinal)..candidate.IndexOf("    runs-on:", StringComparison.Ordinal)];

        // Assert
        tools.ShouldContain("    needs: selection\n", StringComparison.Ordinal);
        tools.ShouldContain(condition, StringComparison.Ordinal, "The tool files are published beside the candidate, so both jobs run or neither does.");
        tools.ShouldContain("fetch-depth: 0", StringComparison.Ordinal, "The version is calculated from the whole history.");
        tools.ShouldNotContain("sparse-checkout:", StringComparison.Ordinal);
        candidate.ShouldContain(versionRun, StringComparison.Ordinal);
        candidate.ShouldContain(calculate, StringComparison.Ordinal);
        tools.ShouldContain(versionRun, StringComparison.Ordinal);
        tools.ShouldContain(calculate, StringComparison.Ordinal);
        candidate.ShouldNotContain("PublishProfile=Native", StringComparison.Ordinal, "Package consumption waits for the candidate job, so it builds packages only.");
        candidate.ShouldNotContain("candidate-tool-assets", StringComparison.Ordinal);
    }

    [Fact]
    public void Candidate_tools_retain_the_natively_packed_assets_and_require_success()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));

        // Act
        var tools = WorkflowJobs.Read(workflow, "candidate-tools");
        var steps = tools.Split("\n      - ", StringSplitOptions.None);
        var pack = steps.ShouldHaveSingleItem(static step => step.Contains(" pack-tool-assets ", StringComparison.Ordinal));
        var retention = steps.ShouldHaveSingleItem(static step => step.Contains("name: candidate-tool-assets\n", StringComparison.Ordinal));

        // Assert
        pack.ShouldContain("          set -euo pipefail\n", StringComparison.Ordinal);
        pack.ShouldContain("dotnet publish tools/SharedKernel.Inventory.Tool -c Release -r linux-x64 -p:PublishProfile=Native ", StringComparison.Ordinal);
        pack.ShouldContain("dotnet publish tools/SharedKernel.CI.Tool -c Release -r linux-x64 -p:PublishProfile=Native ", StringComparison.Ordinal);
        pack.ShouldContain("dotnet publish tools/SharedKernel.RepoConfig.Tool -c Release -r linux-x64 -p:PublishProfile=Native ", StringComparison.Ordinal);
        pack.ShouldContain("dotnet publish tools/SharedKernel.Secrets.Tool -c Release -r linux-x64 -p:PublishProfile=Native ", StringComparison.Ordinal);
        pack.ShouldContain(
            "          cp artifacts/native-repo/SharedKernel.RepoConfig.Tool artifacts/tool-assets/input/repo\n",
            StringComparison.Ordinal,
            "The archive holds the native repo under its command name.");
        pack.ShouldContain(
            "          cp artifacts/native-secrets/SharedKernel.Secrets.Tool artifacts/tool-assets/input/secrets\n",
            StringComparison.Ordinal,
            "The archive holds the native secrets under its command name.");
        pack.ShouldNotContain(
            "libonigwrap.so",
            StringComparison.Ordinal,
            "The native secrets holds no syntax highlighting code, so it never loads the library that is published beside it.");
        pack.ShouldContain(
            "          artifacts/tool-assets/input/ci pack-tool-assets --input artifacts/tool-assets/input --output artifacts/tool-assets/linux-x64"
                + " --version \"$PACKAGE_VERSION\" --revision \"$(git rev-parse HEAD)\" --platform linux-x64\n",
            StringComparison.Ordinal);
        Array.IndexOf(steps, retention).ShouldBeGreaterThan(Array.IndexOf(steps, pack));
        retention.ShouldContain(
            "            artifacts/tool-assets/linux-x64/tool-assets-linux-x64.tar\n            artifacts/tool-assets/linux-x64/tool-assets.json\n",
            StringComparison.Ordinal);
        retention.ShouldContain("          if-no-files-found: error\n", StringComparison.Ordinal);
        retention.ShouldNotContain("        if:", StringComparison.Ordinal);
        tools.ShouldNotContain("continue-on-error:", StringComparison.Ordinal);
        tools.ShouldNotContain("|| true", StringComparison.Ordinal);
        tools.ShouldNotContain("set +e", StringComparison.Ordinal);
    }

    [Fact]
    public void Validation_summary_requires_the_tool_assets_to_have_the_version_of_the_candidate()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));

        // Act
        var candidate = WorkflowJobs.Read(workflow, "candidate");
        var tools = WorkflowJobs.Read(workflow, "candidate-tools");
        var summary = WorkflowJobs.Read(workflow, "validation-summary");
        var needs = summary.Split('\n')
            .Select(static line => line.Trim())
            .ShouldHaveSingleItem(static line => line.StartsWith("needs: [", StringComparison.Ordinal))["needs: [".Length..^1]
            .Split(", ");

        // Assert
        candidate.ShouldContain("    outputs:\n      package_version: ${{ steps.version.outputs.package_version }}\n", StringComparison.Ordinal);
        tools.ShouldContain("    outputs:\n      package_version: ${{ steps.pack.outputs.package_version }}\n", StringComparison.Ordinal);
        tools.ShouldContain(
            "          packed_version=\"$(jq -er '.packageVersion' artifacts/tool-assets/linux-x64/tool-assets.json)\"\n"
                + "          echo \"package_version=$packed_version\" >> \"$GITHUB_OUTPUT\"\n",
            StringComparison.Ordinal,
            "The compared version is the one that the manifest records.");
        needs.ShouldContain("candidate");
        needs.ShouldContain("candidate-tools");
        summary.ShouldContain("          CANDIDATE_VERSION: ${{ needs.candidate.outputs.package_version }}\n", StringComparison.Ordinal);
        summary.ShouldContain("          TOOL_ASSETS_RESULT: ${{ needs.candidate-tools.result }}\n", StringComparison.Ordinal);
        summary.ShouldContain("          TOOL_ASSETS_VERSION: ${{ needs.candidate-tools.outputs.package_version }}\n", StringComparison.Ordinal);
        summary.ShouldContain(
            "            if [[ \"$expected_package_result\" == success && ( -z \"$CANDIDATE_VERSION\" || \"$TOOL_ASSETS_VERSION\" != \"$CANDIDATE_VERSION\" ) ]]; then\n",
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_prerelease_is_published_only_from_a_validated_candidate_of_the_canonical_main_push()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));

        // Act
        var job = WorkflowJobs.Read(workflow, "publish-prerelease");
        var condition = job[(job.IndexOf("    if: >-\n", StringComparison.Ordinal) + "    if: >-\n".Length)..job.IndexOf("    runs-on:", StringComparison.Ordinal)];
        var predicates = condition.Split("&&", StringSplitOptions.TrimEntries).Order(StringComparer.Ordinal).ToArray();

        // Assert
        job.ShouldContain("    needs: [validation-summary, candidate]\n", StringComparison.Ordinal);
        predicates.ShouldBe([
            "!cancelled()",
            "github.event_name == 'push'",
            "github.ref == 'refs/heads/main'",
            "github.repository == 'danigutsch/PandaBear.SharedKernel'",
            "needs.candidate.result == 'success'",
            "needs.validation-summary.result == 'success'"]);
    }

    [Fact]
    public void Only_the_publishing_job_writes_and_it_builds_nothing()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));

        // Act
        var job = WorkflowJobs.Read(workflow, "publish-prerelease");

        // Assert
        job.ShouldContain("    permissions:\n      attestations: write\n      contents: write\n      id-token: write\n    steps:", StringComparison.Ordinal);
        workflow.Replace(job.TrimEnd('\n'), string.Empty, StringComparison.Ordinal).ShouldNotContain(": write", StringComparison.Ordinal);
        job.ShouldNotContain("actions/checkout@", StringComparison.Ordinal);
        job.ShouldNotContain("dotnet ", StringComparison.Ordinal, "A restored package must not run with write permissions.");
        job.Split("GH_TOKEN").Length.ShouldBe(2, "Only the publishing step receives a token.");
    }

    [Fact]
    public void A_prerelease_is_verified_then_attested_then_published()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));
        string[] order =
        [
            ".libraryRevision == $revision and .packageVersion == $version and .libraryDirty == false",
            "sha256sum --check --strict --quiet symbols.sha256",
            "pack-candidate-archive --candidate",
            "sha256sum -- *) > release.sha256",
            "subject-checksums: release.sha256",
            "gh release create",
        ];

        // Act
        var job = WorkflowJobs.Read(workflow, "publish-prerelease");

        // Assert
        job.ShouldContainInOrder(order);
        job.ShouldContain("--target \"$GITHUB_SHA\" --prerelease ", StringComparison.Ordinal);
    }

    [Fact]
    public void Published_candidate_dispatch_consumes_exact_artifacts_on_both_platforms_without_repacking()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));
        var action = File.ReadAllText(Path.Combine(root, ".github", "actions", "read-published-candidate", "action.yml"));

        // Act
        var consumption = WorkflowJobs.Read(workflow, "published-candidate-consumption");
        var steps = consumption.Split("\n      - ", StringSplitOptions.None);
        var discovery = steps.ShouldHaveSingleItem(static step => step.Contains("uses: ./.github/actions/read-published-candidate", StringComparison.Ordinal));
        var historicalCheckout = steps.ShouldHaveSingleItem(static step => step.Contains("ref: ${{ steps.candidate.outputs.library_revision }}", StringComparison.Ordinal));

        // Assert
        workflow.ShouldContain("    if: ${{ inputs.candidate_version == '' && inputs.baseline_candidate_version == '' }}\n", StringComparison.Ordinal);
        consumption.ShouldContain("os: [ubuntu-latest, windows-latest]", StringComparison.Ordinal);
        discovery.ShouldContain("version: ${{ inputs.candidate_version }}", StringComparison.Ordinal);
        discovery.ShouldContain("directory: published-candidate", StringComparison.Ordinal);
        Array.IndexOf(steps, discovery).ShouldBeLessThan(Array.IndexOf(steps, historicalCheckout));
        action.ShouldContain("CANDIDATE_VERSION: ${{ inputs.version }}", StringComparison.Ordinal);
        action.ShouldContain(
            "if ($env:CANDIDATE_VERSION -cnotmatch '^[0-9]+\\.[0-9]+\\.[0-9]+-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*$')", StringComparison.Ordinal);
        action.ShouldContain("--repo $env:GITHUB_REPOSITORY --json isPrerelease,assets\n", StringComparison.Ordinal);
        action.ShouldContain("if ($release.isPrerelease -ne $true)", StringComparison.Ordinal);
        action.ShouldContain("--dir $directory --pattern candidate.json\n", StringComparison.Ordinal);
        action.Split("--pattern").Length.ShouldBe(2, "Only candidate.json is downloaded; stage-candidate downloads and verifies the packages.");
        action.ShouldContain("$candidate.packageVersion -cne $env:CANDIDATE_VERSION", StringComparison.Ordinal);
        action.ShouldContain("Compare-Object $expectedAssets $actualAssets -CaseSensitive", StringComparison.Ordinal);
        action.Split("GH_TOKEN").Length.ShouldBe(2, "Only the manifest discovery action receives a token.");
        consumption.ShouldNotContain("GH_TOKEN", StringComparison.Ordinal);
        consumption.ShouldContain("project: tools/SharedKernel.CI.Tool\n", StringComparison.Ordinal);
        consumption.ShouldContain("project: tools/SharedKernel.Versioning.Tool\n", StringComparison.Ordinal);
        consumption.ShouldContain(
            "-- stage-candidate --pin $manifest --library-root . --output $feed --repository $env:GITHUB_REPOSITORY --forge github\n", StringComparison.Ordinal);
        consumption.ShouldContain("-- consume-candidate --candidate $staged --output $evidence --aot\n", StringComparison.Ordinal);
        consumption.ShouldNotContain("Verify exact clean source revision", StringComparison.Ordinal);
        consumption.ShouldNotContain("-- create-candidate", StringComparison.Ordinal);
        consumption.ShouldContain("if: always()", StringComparison.Ordinal);
        consumption.ShouldContain("published-candidate/consumption.json", StringComparison.Ordinal);
        workflow.ShouldContain("test \"$PUBLISHED_CANDIDATE_RESULT\" = success", StringComparison.Ordinal);
    }

    [Fact]
    public void Published_candidate_comparison_requires_explicit_versions_and_retains_evidence()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci.yml"));

        // Act
        var comparison = WorkflowJobs.Read(workflow, "published-candidate-comparison");
        var selection = WorkflowJobs.Read(workflow, "selection");
        var consumption = WorkflowJobs.Read(workflow, "published-candidate-consumption");
        var summary = WorkflowJobs.Read(workflow, "validation-summary");

        // Assert
        workflow.ShouldContain("      baseline_candidate_version:\n", StringComparison.Ordinal);
        selection.ShouldContain("inputs.candidate_version == '' && inputs.baseline_candidate_version == ''", StringComparison.Ordinal);
        comparison.ShouldContain("github.event_name == 'workflow_dispatch' && inputs.candidate_version != '' && inputs.baseline_candidate_version != ''", StringComparison.Ordinal);
        comparison.ShouldContain("inputs.candidate_version != inputs.baseline_candidate_version", StringComparison.Ordinal);
        consumption.ShouldContain("inputs.candidate_version != inputs.baseline_candidate_version", StringComparison.Ordinal);
        comparison.ShouldContain("ref: ${{ github.sha }}", StringComparison.Ordinal);
        comparison.Split("uses: ./.github/actions/read-published-candidate", StringSplitOptions.None).Length.ShouldBe(3);
        comparison.ShouldContain("ref: ${{ steps.baseline.outputs.library_revision }}", StringComparison.Ordinal);
        comparison.ShouldContain("ref: ${{ steps.candidate.outputs.library_revision }}", StringComparison.Ordinal);
        comparison.ShouldContain("--root \"${source}\" --library-root \"${source}\"", StringComparison.Ordinal);
        comparison.ShouldContain("0|3) test -s \"${report}\"", StringComparison.Ordinal);
        comparison.ShouldContain("*) exit \"${status}\"", StringComparison.Ordinal);
        comparison.ShouldContain("name: published-candidate-api-comparison", StringComparison.Ordinal);
        comparison.ShouldContain("published-api-comparison/api-comparison.json", StringComparison.Ordinal);
        comparison.ShouldContain("published-api-comparison/comparison-failure.txt", StringComparison.Ordinal);
        comparison.ShouldNotContain("contents: write", StringComparison.Ordinal);
        comparison.ShouldNotContain("GH_TOKEN", StringComparison.Ordinal);
        summary.ShouldContain("PUBLISHED_BASELINE_VERSION: ${{ inputs.baseline_candidate_version }}", StringComparison.Ordinal);
        summary.ShouldContain("PUBLISHED_COMPARISON_RESULT: ${{ needs.published-candidate-comparison.result }}", StringComparison.Ordinal);
    }

    [Fact]
    public void Workflows_name_no_framework_or_runtime_version()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var files = Directory.GetFiles(Path.Combine(root, ".github", "workflows"), "*.yml");

        // Act
        var violations = files
            .SelectMany(static file => File.ReadAllLines(file).Select((line, index) => (Name: Path.GetFileName(file), Line: index + 1, Text: line)))
            .Where(static entry => Regex.IsMatch(entry.Text, @"--framework\b|dotnet-version:\s*\d|\bnet\d+\.\d+\b|\b\d+\.0\.x\b", RegexOptions.CultureInvariant))
            .Select(static entry => entry.Name + ":" + entry.Line + ": " + entry.Text.Trim())
            .ToArray();

        // Assert
        files.ShouldNotBeEmpty();
        violations.ShouldBeEmpty("The repository's framework comes from RepositoryTargetFramework; workflows derive runtimes from it.");
    }

    [Fact]
    public void The_setup_action_installs_the_runtime_of_an_older_framework()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var action = File.ReadAllText(Path.Combine(root, ".github", "actions", "setup-dotnet-tool", "action.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);

        // Act
        var runtimeStep = action[action.IndexOf("id: framework", StringComparison.Ordinal)..];

        // Assert
        action.ShouldNotContain("dotnet-version: ${{ inputs.dotnet-version }}", StringComparison.Ordinal);
        runtimeStep.ShouldContain("-getProperty:RepositoryTargetFramework", StringComparison.Ordinal);
        runtimeStep.ShouldContain("dotnet --version", StringComparison.Ordinal);
        runtimeStep.ShouldContain("-lt", StringComparison.Ordinal);
        runtimeStep.ShouldContain("-getProperty:RepositoryTargetFramework | tail -n 1", StringComparison.Ordinal, "Banner lines before the property value must not hide it.");
        runtimeStep.ShouldContain("exit 1", StringComparison.Ordinal, "A value that is not a framework moniker fails the setup instead of installing no runtime.");
        runtimeStep.ShouldContain("steps.framework.outputs.runtime != ''", StringComparison.Ordinal);
        runtimeStep.ShouldContain("dotnet-version: ${{ steps.framework.outputs.runtime }}", StringComparison.Ordinal);
        runtimeStep.ShouldContain("actions/setup-dotnet@", StringComparison.Ordinal);
    }

    [Fact]
    public void The_coverage_job_restores_nothing_and_keeps_no_package_cache()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var action = File.ReadAllText(Path.Combine(root, ".github", "actions", "setup-dotnet-tool", "action.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);
        var reusable = File.ReadAllText(Path.Combine(root, ".github", "workflows", "ci-reusable.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);

        // Act
        var coverage = WorkflowJobs.Read(reusable, "coverage");

        // Assert
        coverage.ShouldNotContain("dotnet restore", StringComparison.Ordinal);
        coverage.ShouldNotContain("stage-candidate", StringComparison.Ordinal);
        coverage.ShouldContain(
            "        uses: ./tool-source/.github/actions/setup-dotnet-tool\n        with:\n          cache: false\n",
            StringComparison.Ordinal,
            "Without a restore the packages folder does not exist, and on a cache miss the post step of actions/setup-dotnet fails the job when it saves that folder.");
        action.ShouldContain("        cache: ${{ inputs.cache }}\n", StringComparison.Ordinal);
        action.ShouldContain("  cache:\n", StringComparison.Ordinal);
    }

    [Fact]
    public void The_preview_workflow_is_manual_and_scheduled_and_not_required()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "dotnet-preview.yml")).Replace("\r\n", "\n", StringComparison.Ordinal);
        var pins = File.ReadAllText(Path.Combine(root, ".github", "action-pins.json"));

        // Act
        var trigger = workflow[workflow.IndexOf("\non:\n", StringComparison.Ordinal)..workflow.IndexOf("\npermissions:", StringComparison.Ordinal)];
        var uses = Regex.Matches(workflow, @"uses:\s*(\S+)", RegexOptions.CultureInvariant).Select(static match => match.Groups[1].Value).ToArray();

        // Assert
        trigger.ShouldContain("\n  schedule:\n", StringComparison.Ordinal);
        trigger.ShouldContain("\n  workflow_dispatch:", StringComparison.Ordinal);
        trigger.ShouldNotContain("pull_request", StringComparison.Ordinal);
        trigger.ShouldNotContain("push:", StringComparison.Ordinal);
        workflow.ShouldContain("\npermissions:\n  contents: read\n", StringComparison.Ordinal);
        workflow.ShouldNotContain("write", StringComparison.Ordinal);
        workflow.ShouldContain("releases-index.json", StringComparison.Ordinal);
        workflow.ShouldContain("::notice::", StringComparison.Ordinal);
        workflow.ShouldContain("-p:RestorePackagesWithLockFile=false", StringComparison.Ordinal);
        workflow.ShouldContain("-p:RestoreLockedMode=false", StringComparison.Ordinal);
        workflow.ShouldContain("-p:RepositoryTargetFramework=", StringComparison.Ordinal);
        workflow.ShouldContain("dotnet-quality: preview", StringComparison.Ordinal);
        workflow.ShouldContain("--dotnet-test --solution SharedKernel.slnx -c Release --no-build --no-restore", StringComparison.Ordinal,
            "All preview test assemblies must borrow the same running services for the full solution invocation.");
        workflow.ShouldNotContain("rm global.json", StringComparison.Ordinal, "global.json selects the Microsoft.Testing.Platform runner.");
        workflow.ShouldContain("\"allowPrerelease\": true", StringComparison.Ordinal);
        uses.ShouldNotBeEmpty();
        uses.Where(use => !Regex.IsMatch(use, "@[0-9a-f]{40}$", RegexOptions.CultureInvariant) || !pins.Contains(use.Split('@')[0], StringComparison.Ordinal))
            .ShouldBeEmpty("Every action is pinned to a full SHA listed in .github/action-pins.json.");
    }

    [Fact]
    public void Reusable_workflows_leave_the_output_of_dotnet_to_the_tests()
    {
        // Arrange
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var workflows = Directory.GetFiles(Path.Combine(root, ".github", "workflows"), "*-reusable.yml");

        // Act
        var verbose = workflows.Where(static workflow => File.ReadAllText(workflow).Contains("DOTNET_CLI_CONTEXT_VERBOSE", StringComparison.Ordinal))
            .Select(Path.GetFileName);

        // Assert
        workflows.ShouldNotBeEmpty();
        verbose.ShouldBeEmpty(
            "Every dotnet process that a test starts inherits the variable and then prints a telemetry line before its output, which breaks a tool that reads that output, such as dotnet-ef.");
    }
}
