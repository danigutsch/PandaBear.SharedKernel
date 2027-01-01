using SharedKernel.CI.Tool.Tests.Conventions;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Guards the <c>select</c> command: its Git comparison, its plan files, and its GitHub Actions outputs.</summary>
[TestScope(TestScope.Component)]
public static class SelectionCommandTests
{
    private const string BaseRevision = "0123456789abcdef0123456789abcdef01234567";

    private const string LibrarySlice = """{ "name": "library", "projects": [] }""";

    [Fact]
    public static async Task An_empty_diff_writes_the_pinned_outputs_and_no_filter()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        var githubOutput = Path.Combine(repository.Root, "github-output.txt");
        await File.WriteAllTextAsync(githubOutput, "existing=value\n", ct);

        // Act
        var result = await RepositoryToolInvocation.Run(
            repository.Root, ["select", "--base", BaseRevision, "--github-output", "github-output.txt"], new ProcessLog().Run, ct);

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldBe("No path changed between the base and HEAD.\n");
        var outputs = await File.ReadAllTextAsync(githubOutput, ct);
        outputs.ShouldBe("existing=value\nbuild_required=false\ndocumentation_only=true\nfull_validation=false\nmatrix=[]\nlibrary_required=false\n");
        var selection = Path.Combine(repository.Root, "TestResults", "selection");
        string?[] files = [.. Directory.EnumerateFiles(selection).Select(Path.GetFileName)];
        files.ShouldBe(["selection.json"]);
        var plan = await SelectionTestFiles.ReadPlan(selection, ct);
        plan.Revision.ShouldBe("fixture");
        plan.ComparisonBase.ShouldBe(BaseRevision);
        plan.FullValidation.ShouldBeFalse();
        plan.BuildRequired.ShouldBeFalse();
        plan.DocumentationOnly.ShouldBeTrue();
        plan.BuildProjects.ShouldBeEmpty();
        var slice = plan.Slices.ShouldHaveSingleItem();
        slice.Name.ShouldBe("library");
        slice.Required.ShouldBeFalse();
        slice.Tests.ShouldBeEmpty();
    }

    [Fact]
    public static async Task A_selective_change_writes_the_pinned_slice_and_build_filters()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        repository.AddTestProject("tests/Unrelated.Tests/Unrelated.Tests.csproj");
        repository.AddTestProject("tests/Hosted.Tests/Hosted.Tests.csproj");
        repository.Configure("""
            [
              { "name": "library", "projects": [] },
              { "name": "hosted", "projects": ["tests/Hosted.Tests/Hosted.Tests.csproj"] }
            ]
            """);
        var processes = new ProcessLog(SelectionTestFiles.Git(diff: "src/Core/Changed.cs\0"));
        var githubOutput = Path.Combine(repository.Root, "github-output.txt");

        // Act
        var result = await RepositoryToolInvocation.Run(
            repository.Root, ["select", "--base", BaseRevision, "--github-output", githubOutput], processes.Run, ct);

        // Assert
        result.ShouldSucceed();
        var selection = Path.Combine(repository.Root, "TestResults", "selection");
        var library = await File.ReadAllTextAsync(Path.Combine(selection, "library.slnf"), ct);
        var build = await File.ReadAllTextAsync(Path.Combine(selection, "build.slnf"), ct);
        var outputs = await File.ReadAllTextAsync(githubOutput, ct);
        library.ShouldBe("""
            {
              "solution": {
                "path": "../../SharedKernel.slnx",
                "projects": [
                  "tests/Core.Tests/Core.Tests.csproj"
                ]
              }
            }

            """.ReplaceLineEndings("\n"));
        build.ShouldBe("""
            {
              "solution": {
                "path": "../../SharedKernel.slnx",
                "projects": [
                  "src/Core/Core.csproj",
                  "src/Dependent/Dependent.csproj"
                ]
              }
            }

            """.ReplaceLineEndings("\n"));
        var affected = await SelectionTestFiles.Projects(selection, "affected.build", ct);
        affected.ShouldBe(["src/Core/Core.csproj", "src/Dependent/Dependent.csproj", "tests/Core.Tests/Core.Tests.csproj"]);
        var changedPaths = await File.ReadAllTextAsync(Path.Combine(selection, "changed-paths.nul"), ct);
        changedPaths.ShouldBe("src/Core/Changed.cs\0");
        File.Exists(Path.Combine(selection, "hosted.slnf")).ShouldBeFalse();
        outputs.ShouldBe(
            "build_required=true\ndocumentation_only=false\nfull_validation=false\nmatrix=[{\"id\":\"library\",\"slice\":\"library\",\"shard\":\"\"}]\nlibrary_required=true\nhosted_required=false\n");
        var plan = await SelectionTestFiles.ReadPlan(selection, ct);
        plan.Slices[0].Tests.ShouldHaveSingleItem().SelectedBy.ShouldBe(["src/Core/Changed.cs"]);
        result.Output.ShouldContain("src/Core/Changed.cs: owned by src/Core/Core.csproj.", StringComparison.Ordinal);
    }

    [Fact]
    public static async Task A_package_version_change_builds_every_project_and_selects_through_the_changed_lock_files()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = SelectionTestFiles.PackageVersionRepository();
        var processes = new ProcessLog(SelectionTestFiles.Git(
            diff: "Directory.Packages.props\0tests/Core.Tests/packages.lock.json\0",
            show: SelectionTestFiles.PackageVersions.Replace("5.0.0", "4.0.0", StringComparison.Ordinal)));

        // Act
        var result = await RepositoryToolInvocation.Run(repository.Root, ["select", "--base", BaseRevision], processes.Run, ct);

        // Assert
        result.ShouldSucceed();
        var selection = Path.Combine(repository.Root, "TestResults", "selection");
        var plan = await SelectionTestFiles.ReadPlan(selection, ct);
        plan.FullValidation.ShouldBeFalse("Only package versions changed, so the changed lock files bound the tests.");
        SelectionTestFiles.Tests(plan, "library").ShouldBe(["tests/Core.Tests/Core.Tests.csproj"]);
        plan.BuildProjects.Count.ShouldBe(4, "A package version change builds the whole solution.");
        processes.Commands.ShouldContain("git show " + BaseRevision + ":Directory.Packages.props");
        result.Output.ShouldContain(
            "Directory.Packages.props: only package versions changed, so every project is built and the changed lock files select the tests.",
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup><ItemGroup><PackageVersion Include="Shouldly" Version="5.0.0" /></ItemGroup></Project>""", true)]
    [InlineData("""<Project><ItemGroup><PackageVersion Include="Shouldly" Version="4.0.0" /></ItemGroup></Project>""", false)]
    [InlineData(null, true)]
    public static async Task A_package_file_change_that_lock_files_do_not_bound_selects_every_test_project(string? before, bool lockFiles)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = SelectionTestFiles.PackageVersionRepository();
        if (!lockFiles)
        {
            File.Delete(Path.Combine(repository.Root, "tests/Unrelated.Tests/packages.lock.json"));
        }

        var processes = new ProcessLog(SelectionTestFiles.Git(diff: "Directory.Packages.props\0tests/Core.Tests/packages.lock.json\0", show: before));

        // Act
        var result = await RepositoryToolInvocation.Run(repository.Root, ["select", "--base", BaseRevision], processes.Run, ct);

        // Assert
        result.ShouldSucceed();
        var plan = await SelectionTestFiles.ReadPlan(Path.Combine(repository.Root, "TestResults", "selection"), ct);
        plan.FullValidation.ShouldBeTrue("A property change, a file without a base version, or a test project without a lock file is not bounded by lock files.");
        plan.Reasons.ShouldHaveSingleItem().ShouldBe("Full validation: Directory.Packages.props: matches the full-validation pattern *.props.");
    }

    [Theory]
    [InlineData("benchmarks/Speed/Changed.cs", true)]
    [InlineData("src/Core/Changed.cs", false)]
    public static async Task Quality_filter_includes_governed_projects_required_checks_and_the_affected_build(string path, bool benchmark)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        repository.WriteFile("src/Core/Core.csproj", """
            <Project><PropertyGroup><PackageId>Fixture.Core</PackageId></PropertyGroup></Project>
            """);
        repository.AddProject("benchmarks/Speed/Speed.csproj", """
            <Project><PropertyGroup><IsPackable>false</IsPackable></PropertyGroup></Project>
            """);
        repository.AddProject("src/Packaged/Packaged.csproj", """
            <Project><PropertyGroup><PackageId>Fixture.Packaged</PackageId></PropertyGroup></Project>
            """);
        repository.AddProject("src/OptedIn/OptedIn.csproj", """
            <Project><PropertyGroup><GovernedLiteralProject>true</GovernedLiteralProject><IsPackable>false</IsPackable></PropertyGroup></Project>
            """);
        repository.AddProject("src/OptedOut/OptedOut.csproj", """
            <Project><PropertyGroup><PackageId>Fixture.OptedOut</PackageId><IsPackable>false</IsPackable></PropertyGroup></Project>
            """);
        repository.AddProject("src/Other/Other.csproj", """
            <Project><PropertyGroup><PackageId>Other.Unrelated</PackageId></PropertyGroup></Project>
            """);
        repository.AddTestProject("tests/Quality.Tests/Quality.Tests.csproj");
        repository.AddTestProject("tests/Unrelated.Tests/Unrelated.Tests.csproj");
        repository.ConfigureQualityBuild("tests/Quality.Tests/Quality.Tests.csproj");
        var processes = new ProcessLog(SelectionTestFiles.Git(diff: path + "\0"));

        // Act
        var result = await RepositoryToolInvocation.Run(repository.Root, ["select", "--base", BaseRevision], processes.Run, ct);

        // Assert
        result.ShouldSucceed();
        var selection = Path.Combine(repository.Root, "TestResults", "selection");
        var affected = benchmark
            ? new[] { "benchmarks/Speed/Speed.csproj" }
            : ["src/Core/Core.csproj", "src/Dependent/Dependent.csproj", "tests/Core.Tests/Core.Tests.csproj"];
        var affectedProjects = await SelectionTestFiles.Projects(selection, "affected.build", ct);
        affectedProjects.ShouldBe(affected);
        string[] quality =
        [
            .. affected,
            "src/Core/Core.csproj",
            "src/OptedIn/OptedIn.csproj",
            "src/Packaged/Packaged.csproj",
            "tests/Quality.Tests/Quality.Tests.csproj",
        ];
        var qualityProjects = await SelectionTestFiles.Projects(selection, "quality.build", ct);
        qualityProjects.ShouldBe([.. quality.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public static async Task Full_validation_discards_an_old_quality_filter()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        repository.ConfigureQualityBuild("tests/Core.Tests/Core.Tests.csproj");
        const string filter = "TestResults/selection/quality.build.slnf";
        repository.WriteFile(filter, "{}");

        // Act
        var result = await RepositoryToolInvocation.Run(repository.Root, ["select"], new ProcessLog().Run, ct);

        // Assert
        result.ShouldSucceed();
        var selection = Path.Combine(repository.Root, "TestResults", "selection");
        var plan = await SelectionTestFiles.ReadPlan(selection, ct);
        plan.FullValidation.ShouldBeTrue();
        File.Exists(Path.Combine(repository.Root, filter)).ShouldBeFalse();
    }

    [Fact]
    public static async Task A_quality_filter_project_must_belong_to_the_solution()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        repository.ConfigureQualityBuild("tests/Missing.Tests/Missing.Tests.csproj");
        var processes = new ProcessLog(SelectionTestFiles.Git("src/Core/Changed.cs\0"));

        // Act
        var result = await RepositoryToolInvocation.Run(repository.Root, ["select", "--base", BaseRevision], processes.Run, ct);

        // Assert
        result.ShouldFail(2, "$.qualityBuild.projects");
        result.Error.ShouldContain("is not a project", StringComparison.Ordinal);
    }

    [Fact]
    public static async Task A_slice_service_changes_neither_the_plan_nor_the_filters_nor_the_outputs()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        repository.AddTestProject("tests/Hosted.Tests/Hosted.Tests.csproj", "src/Core/Core.csproj");
        repository.AddProject("tests/Host/Host.csproj", """<Project />""");
        var processes = new ProcessLog(SelectionTestFiles.Git(diff: "src/Core/Changed.cs\0"));
        const string hosted = """{ "name": "hosted", "projects": ["tests/Hosted.Tests/Hosted.Tests.csproj"]""";
        const string service = """, "service": { "project": "tests/Host/Host.csproj", "readyFileVariable": "APP_READY_FILE", "valueVariables": ["APP_VALUE"] }""";

        // Act
        var without = await SelectionTestFiles.SelectedFiles(repository, processes, "[" + LibrarySlice + ", " + hosted + " }]", "without", BaseRevision, ct);
        var with = await SelectionTestFiles.SelectedFiles(repository, processes, "[" + LibrarySlice + ", " + hosted + service + " }]", "with", BaseRevision, ct);

        // Assert
        with.ShouldBe(without, "A service is started by run; selection neither lists its project nor changes what a slice selects.");
    }

    [Fact]
    public static async Task A_slice_with_a_shard_size_becomes_one_matrix_entry_for_each_shard_of_its_selected_test_projects()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        repository.AddTestProject("tests/Other.Tests/Other.Tests.csproj");
        repository.AddTestProject("tests/Hosted.Tests/Hosted.Tests.csproj");
        repository.WriteFile(".config/test-durations.json", """{ "tests/Core.Tests/Core.Tests.csproj": 2, "tests/Hosted.Tests/Hosted.Tests.csproj": 3 }""");
        repository.Configure("""
            [
              { "name": "library", "projects": [], "shardSeconds": 2 },
              { "name": "hosted", "projects": ["tests/Hosted.Tests/Hosted.Tests.csproj"] }
            ]
            """);
        var githubOutput = Path.Combine(repository.Root, "github-output.txt");

        // Act
        var result = await RepositoryToolInvocation.Run(repository.Root, ["select", "--github-output", githubOutput], new ProcessLog().Run, ct);

        // Assert
        result.ShouldSucceed();
        var outputs = await File.ReadAllTextAsync(githubOutput, ct);
        outputs.ShouldContain(
            "matrix=[{\"id\":\"library-1\",\"slice\":\"library\",\"shard\":\"1/2\"},{\"id\":\"library-2\",\"slice\":\"library\",\"shard\":\"2/2\"},{\"id\":\"hosted\",\"slice\":\"hosted\",\"shard\":\"\"}]\n",
            StringComparison.Ordinal,
            "Two measured seconds and one for the unmeasured project, at two a shard, are two shards; a slice without a size is one job whatever its time.");
    }

    [Fact]
    public static async Task A_slice_with_a_runner_names_it_in_its_matrix_entry()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        repository.Configure("""
            [
              { "name": "library", "projects": [] },
              { "name": "windows", "runner": "windows-latest", "projects": ["tests/Core.Tests/Core.Tests.csproj"] }
            ]
            """);
        var githubOutput = Path.Combine(repository.Root, "github-output.txt");

        // Act
        var result = await RepositoryToolInvocation.Run(repository.Root, ["select", "--github-output", githubOutput], new ProcessLog().Run, ct);

        // Assert
        result.ShouldSucceed();
        var outputs = await File.ReadAllTextAsync(githubOutput, ct);
        outputs.ShouldContain(
            "matrix=[{\"id\":\"library\",\"slice\":\"library\",\"shard\":\"\"},{\"id\":\"windows\",\"slice\":\"windows\",\"shard\":\"\",\"runner\":\"windows-latest\"}]\n",
            StringComparison.Ordinal);
    }

    [Fact]
    public static async Task Full_validation_writes_complete_filters_for_every_slice()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        repository.AddTestProject("tests/Hosted.Tests/Hosted.Tests.csproj");
        repository.Configure("""
            [
              { "name": "library", "projects": [] },
              { "name": "hosted", "projects": ["tests/Hosted.Tests/Hosted.Tests.csproj"] }
            ]
            """);
        var githubOutput = Path.Combine(repository.Root, "github-output.txt");

        // Act
        var result = await RepositoryToolInvocation.Run(repository.Root, ["select", "--github-output", githubOutput], new ProcessLog().Run, ct);

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldBe("Full validation: no --base revision.\n");
        var selection = Path.Combine(repository.Root, "TestResults", "selection");
        var library = await SelectionTestFiles.Projects(selection, "library", ct);
        var hosted = await SelectionTestFiles.Projects(selection, "hosted", ct);
        var build = await SelectionTestFiles.Projects(selection, "build", ct);
        var outputs = await File.ReadAllTextAsync(githubOutput, ct);
        var plan = await SelectionTestFiles.ReadPlan(selection, ct);
        library.ShouldBe(["tests/Core.Tests/Core.Tests.csproj"]);
        hosted.ShouldBe(["tests/Hosted.Tests/Hosted.Tests.csproj"]);
        build.ShouldBe(["src/Core/Core.csproj", "src/Dependent/Dependent.csproj", "tests/Core.Tests/Core.Tests.csproj", "tests/Hosted.Tests/Hosted.Tests.csproj"]);
        outputs.ShouldBe("build_required=true\ndocumentation_only=false\nfull_validation=true\nmatrix=[{\"id\":\"library\",\"slice\":\"library\",\"shard\":\"\"},{\"id\":\"hosted\",\"slice\":\"hosted\",\"shard\":\"\"}]\nlibrary_required=true\nhosted_required=true\n");
        plan.FullValidation.ShouldBeTrue();
    }

    [Fact]
    public static async Task Selection_compares_the_base_with_head_in_the_repository_root()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        var processes = new ProcessLog(SelectionTestFiles.Git(diff: "src/Core/Changed.cs\0"));

        // Act
        var result = await RepositoryToolInvocation.Run(Path.GetTempPath(), ["select", "--base", BaseRevision, "--root", repository.Root], processes.Run, ct);

        // Assert
        result.ShouldSucceed();
        processes.Commands.ShouldBe(
        [
            "git merge-base --is-ancestor " + BaseRevision + " HEAD",
            "git diff --name-only --no-renames -z " + BaseRevision + "...HEAD --",
            "git rev-parse HEAD",
        ]);
        processes.Calls.ShouldAllSatisfy(call => call.WorkingDirectory.ShouldBe(repository.Root));
        result.Error.ShouldBe(string.Empty);
    }

    [Fact]
    public static async Task Documentation_changes_list_the_tracked_build_files_to_check_that_they_are_inert()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        repository.WriteFile("src/Core/Core.csproj", """<Project><Target Name="T"><Exec Command="true" /></Target></Project>""");
        var processes = new ProcessLog(SelectionTestFiles.Git(diff: "docs/guide.md\0", files: "src/Core/Core.csproj\0src/Dependent/Dependent.csproj\0"));

        // Act
        var result = await RepositoryToolInvocation.Run(repository.Root, ["select", "--base", BaseRevision], processes.Run, ct);

        // Assert
        result.ShouldSucceed();
        processes.Commands.ShouldContain("git ls-files -z -- *.csproj *.props *.targets");
        result.Output.ShouldBe(
            "Full validation: docs/guide.md: documentation patterns apply only while every tracked build file is inert, and src/Core/Core.csproj uses Exec.\n");
    }

    [Theory]
    [InlineData("", "Full validation: no --base revision.")]
    [InlineData("abc123", "Full validation: --base is not a full hexadecimal Git object ID.")]
    [InlineData("-p", "Full validation: --base is not a full hexadecimal Git object ID.")]
    [InlineData("--output=changes.txt", "Full validation: --base is not a full hexadecimal Git object ID.")]
    public static async Task An_empty_or_invalid_base_selects_full_validation_without_comparing(string revision, string reason)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        var processes = new ProcessLog();

        // Act
        var result = await RepositoryToolInvocation.Run(repository.Root, ["select", "--base", revision], processes.Run, ct);

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldBe(reason + "\n");
        processes.Commands.ShouldBe(["git rev-parse HEAD"]);
        File.Exists(Path.Combine(repository.Root, "changes.txt")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("merge-base", "Full validation: --base " + BaseRevision + " is not an ancestor of HEAD in this checkout.")]
    [InlineData("diff", "Full validation: git diff " + BaseRevision + "...HEAD failed or did not finish within 30 seconds.")]
    public static async Task A_base_that_is_not_an_ancestor_or_a_failed_diff_selects_full_validation(string failing, string reason)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        var processes = new ProcessLog((_, arguments, _) => arguments[0] == failing
            ? throw new InvalidOperationException("Command failed (1): git " + failing)
            : Task.FromResult(arguments[0] == "rev-parse" ? "fixture" : string.Empty));

        // Act
        var result = await RepositoryToolInvocation.Run(repository.Root, ["select", "--base", BaseRevision], processes.Run, ct);

        // Assert
        result.ShouldSucceed();
        var plan = await SelectionTestFiles.ReadPlan(Path.Combine(repository.Root, "TestResults", "selection"), ct);
        result.Output.ShouldBe(reason + "\n");
        plan.FullValidation.ShouldBeTrue();
    }

    [Fact]
    public static async Task A_git_command_that_runs_longer_than_thirty_seconds_selects_full_validation()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        var time = new ImmediateTimeProvider(TimeSpan.FromSeconds(30));
        var processes = new ProcessLog(async (_, arguments, ct) =>
        {
            if (arguments[0] == "diff")
            {
                await Task.Delay(Timeout.Infinite, ct);
            }

            return arguments[0] == "rev-parse" ? "fixture" : string.Empty;
        });
        using var output = new InvariantStringWriter();

        // Act
        await new TestSelector(processes.Machine(time)).Select(
            repository.Root, Path.Combine(repository.Root, "plan"), BaseRevision, null, output, TextWriter.Null, ct);

        // Assert
        time.Timers.ShouldAllSatisfy(static timer => timer.ShouldBe(TimeSpan.FromSeconds(30)));
        output.ToString().ShouldBe("Full validation: git diff " + BaseRevision + "...HEAD failed or did not finish within 30 seconds.\n");
    }

    [Fact]
    public static async Task Selection_without_git_history_selects_every_test_project_and_reports_the_missing_revision_on_standard_error()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        var processes = new ProcessLog(static (_, _, _) => throw new InvalidOperationException("Not a Git checkout."));

        // Act
        var result = await RepositoryToolInvocation.Run(repository.Root, ["select", "--base", BaseRevision], processes.Run, ct);

        // Assert
        result.ShouldSucceed();
        var plan = await SelectionTestFiles.ReadPlan(Path.Combine(repository.Root, "TestResults", "selection"), ct);
        plan.Revision.ShouldBe("unavailable");
        plan.FullValidation.ShouldBeTrue();
        result.Error.ShouldContain("Selection revision unavailable", StringComparison.Ordinal);
        result.Output.ShouldNotContain("Selection revision unavailable", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("merge-base")]
    [InlineData("diff")]
    [InlineData("rev-parse")]
    public static async Task Selection_treats_a_git_failure_after_cancellation_as_the_cancellation(string gitCommand)
    {
        // Arrange
        using var repository = new RepositoryTestScope();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var processes = new ProcessLog(async (_, arguments, _) =>
        {
            if (arguments[0] == gitCommand)
            {
                // WHY: Ctrl+C also stops Git, which can fail before the token is observed.
                await cancellation.CancelAsync();
                throw new InvalidOperationException("Command failed (130): git " + gitCommand);
            }

            return arguments[0] == "rev-parse" ? "fixture" : "src/Core/Changed.cs\0";
        });

        // Act
        var result = await RepositoryToolInvocation.Run(repository.Root, ["select", "--base", BaseRevision], processes.Run, cancellation.Token);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldBe(string.Empty);
        result.Error.ShouldBe(string.Empty);
        processes.Calls[^1].Arguments[0].ShouldBe(gitCommand);
        File.Exists(Path.Combine(repository.Root, "TestResults", "selection", "selection.json")).ShouldBeFalse();
    }

    [Fact]
    public static async Task Selection_writes_the_plan_under_the_root_and_removes_stale_selective_outputs()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        repository.WriteFile("plans/current/removed.slnf", "{}");
        repository.WriteFile("plans/current/changed-paths.nul", "src/Old.cs\0");

        // Act
        var result = await RepositoryToolInvocation.Run(
            Path.GetDirectoryName(repository.Root)!, ["select", "--root", repository.Root, "--selection", "plans/current"], new ProcessLog().Run, ct);

        // Assert
        result.ShouldSucceed();
        string?[] files = [.. Directory.EnumerateFiles(Path.Combine(repository.Root, "plans", "current")).Select(Path.GetFileName).Order(StringComparer.Ordinal)];
        files.ShouldBe(["build.slnf", "library.slnf", "selection.json"]);
        Directory.Exists(Path.Combine(repository.Root, "TestResults")).ShouldBeFalse();
    }

    [Fact]
    public static async Task Changed_paths_are_escaped_in_the_reasons_on_standard_output()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        var processes = new ProcessLog(SelectionTestFiles.Git(diff: "src/Core/a\nb_required=true.cs\0"));

        // Act
        var result = await RepositoryToolInvocation.Run(repository.Root, ["select", "--base", BaseRevision], processes.Run, ct);

        // Assert
        result.ShouldSucceed();
        var lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        lines.ShouldNotContain(static line => line.StartsWith("b_required", StringComparison.Ordinal));
        lines[0].ShouldStartWith("src/Core/a", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, ".config/sharedkernel-ci.json does not exist.")]
    [InlineData("{\"version\": 1}", ".config/sharedkernel-ci.json is not valid at $ (line 1).")]
    public static async Task An_invalid_configuration_fails_with_the_domain_exit_code(string? configuration, string expected)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = new RepositoryTestScope();
        var path = Path.Combine(repository.Root, ".config", "sharedkernel-ci.json");
        if (configuration is null)
        {
            File.Delete(path);
        }
        else
        {
            await File.WriteAllTextAsync(path, configuration, ct);
        }

        var processes = new ProcessLog();

        // Act
        var result = await RepositoryToolInvocation.Run(repository.Root, ["select"], processes.Run, ct);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldStartWith(expected, StringComparison.Ordinal);
        processes.Calls.ShouldBeEmpty();
    }

    [Fact]
    public static async Task A_documentation_change_in_this_repository_is_documentation_only()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        using var scratch = new RepositoryTestScope();
        var selection = Path.Combine(scratch.Root, "plan");
        var githubOutput = Path.Combine(scratch.Root, "github-output.txt");

        // Act
        var result = await RepositoryToolInvocation.Run(
            root, ["select", "--base", BaseRevision, "--selection", selection, "--github-output", githubOutput], SelectionTestFiles.CheckoutGit("docs/development.md"), ct);

        // Assert
        var outputs = await File.ReadAllTextAsync(githubOutput, ct);
        result.ShouldSucceed();
        outputs.ShouldStartWith("build_required=false\ndocumentation_only=true\nfull_validation=false\nmatrix=[]\n", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("src/SharedKernel/SharedKernel.Results/Result.cs", "src/SharedKernel/SharedKernel.Results/SharedKernel.Results.csproj")]
    [InlineData("src/SharedKernel/SharedKernel.Tabular/CsvDocument.cs", "src/SharedKernel/SharedKernel.Tabular/SharedKernel.Tabular.csproj")]
    public static async Task A_library_change_in_this_repository_selects_the_dependent_and_the_always_selected_test_projects(string path, string library)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        var configuration = await CiConfigurationFile.Read(root, ct);
        var graph = SolutionGraph.Load(root, configuration.Solution);
        using var scratch = new RepositoryTestScope();
        var selection = Path.Combine(scratch.Root, "plan");

        // Act
        var result = await RepositoryToolInvocation.Run(root, ["select", "--base", BaseRevision, "--selection", selection], SelectionTestFiles.CheckoutGit(path), ct);
        var plan = await SelectionTestFiles.ReadPlan(selection, ct);

        // Assert
        result.ShouldSucceed();
        plan.FullValidation.ShouldBeFalse(string.Join('\n', plan.Reasons));
        plan.BuildRequired.ShouldBeTrue("A library change runs the candidate job, which packs and consumes every package.");
        // WHY: A slice with a runner repeats test projects of another slice.
        var selected = plan.Slices.SelectMany(static slice => slice.Tests).Select(static test => test.Project).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        selected.ShouldNotBeEmpty();
        selected.ShouldBe([.. graph.Tests.Where(test => graph.Closure(test).Contains(library)).Union(configuration.Selection.AlwaysSelected).Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public static async Task A_leaf_library_change_in_this_repository_selects_only_its_own_tests_besides_the_always_selected_ones()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var root = PackagingConventionTestFiles.GetRepositoryRoot();
        using var scratch = new RepositoryTestScope();
        var selection = Path.Combine(scratch.Root, "plan");

        // Act
        var result = await RepositoryToolInvocation.Run(
            root, ["select", "--base", BaseRevision, "--selection", selection], SelectionTestFiles.CheckoutGit("src/SharedKernel/SharedKernel.Tabular/CsvDocument.cs"), ct);
        var plan = await SelectionTestFiles.ReadPlan(selection, ct);

        // Assert
        result.ShouldSucceed();
        plan.Slices.SelectMany(static slice => slice.Tests).Where(static test => test.SelectedBy is not ["alwaysSelected"]).Select(static test => test.Project).ShouldBe(["tests/SharedKernel.Tabular.Tests.Unit/SharedKernel.Tabular.Tests.Unit.csproj"]);
    }
}
