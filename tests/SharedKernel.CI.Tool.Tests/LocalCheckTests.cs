namespace SharedKernel.CI.Tool.Tests;

/// <summary>Guards the <c>local-check</c> command: its lanes, its report of what could not run, its exit codes, and its refusal to pass having checked nothing.</summary>
public sealed class LocalCheckTests
{
    [Fact]
    public async Task The_lanes_run_the_socket_free_commands_with_node_reuse_off_and_the_test_host_directly()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var check = LocalCheckScenario.CoreChange();
        var host = LocalCheckScript.FullPath(check.Repository.Root, LocalCheckScript.TestHost);

        // Act
        var result = await RepositoryToolInvocation.Run(check.Repository.Root, LocalCheckReport.Check("--", "--filter-trait", "Category=Fast"), check.Processes, static _ => throw new InvalidOperationException("No service starts."), ct);

        // Assert
        result.ShouldSucceed();
        check.Processes.Commands.ShouldContain(command => command.StartsWith("dotnet format whitespace --folder " + LocalCheckScript.FullPath(check.Repository.Root, "src/Core") + " --verify-no-changes --exclude bin/ obj/", StringComparison.Ordinal));
        check.Processes.Commands.ShouldContain(command => command.StartsWith("dotnet restore ", StringComparison.Ordinal) && command.EndsWith(" --locked-mode -m:1 -nodeReuse:false", StringComparison.Ordinal));
        check.Processes.Commands.ShouldContain(command => command.StartsWith("dotnet build ", StringComparison.Ordinal) && command.EndsWith(" -c Debug --no-restore -m:1 -nodeReuse:false", StringComparison.Ordinal));
        check.Processes.Commands.ShouldContain(host + " --progress off --filter-trait Category=Fast");
        check.Processes.Commands.ShouldNotContain(command => command.StartsWith("dotnet test", StringComparison.Ordinal), "dotnet test needs a socket.");
        check.Processes.Commands.ShouldNotContain(command => command.Contains("--coverlet", StringComparison.Ordinal));
        var dotnet = check.Processes.Calls.Where(static call => call.FileName == "dotnet" || call.FileName.EndsWith("Core.Tests", StringComparison.Ordinal)).ToArray();
        dotnet.ShouldNotBeEmpty();
        foreach (var call in dotnet)
        {
            call.Environment.ShouldNotBeNull();
            call.Environment["MSBUILDDISABLENODEREUSE"].ShouldBe("1");
            call.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"].ShouldBe("0");
        }
    }

    [Fact]
    public async Task Only_the_directories_of_the_changed_projects_are_checked_for_whitespace()
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();
        check.Script.Diff = "src/Dependent/Changed.cs\0";

        // Act
        var result = await check.Check();

        // Assert
        result.ShouldSucceed();
        var folders = check.Processes.Commands.Where(static command => command.StartsWith("dotnet format", StringComparison.Ordinal)).ToArray();
        folders.Length.ShouldBe(2);
        folders.ShouldContain(command => command.Contains(LocalCheckScript.FullPath(check.Repository.Root, "src/Dependent"), StringComparison.Ordinal));
        folders.ShouldContain(command => command.Contains(LocalCheckScript.FullPath(check.Repository.Root, "tests/Core.Tests"), StringComparison.Ordinal));
        folders.ShouldNotContain(command => command.Contains(LocalCheckScript.FullPath(check.Repository.Root, "src/Core"), StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_working_tree_changes_select_projects_too()
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();
        check.Script.Diff = string.Empty;

        // Act
        var result = await check.Check();

        // Assert
        check.Processes.Commands.ShouldContain("git diff --name-only --no-renames -z HEAD --");
        check.Processes.Commands.ShouldContain("git ls-files -z --others --exclude-standard");
        result.ShouldFail(2, "selected no project");
    }

    [Fact]
    public async Task Bad_whitespace_fails_the_lane_names_the_file_and_exits_two_while_the_other_lanes_still_run()
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();
        var bad = Path.Combine(check.Repository.Root, "src/Core/Bad.cs");
        check.Script.Fail = (_, arguments) => arguments is ["format", "whitespace", "--folder", var folder, ..] && folder.EndsWith("Core", StringComparison.Ordinal)
            ? LocalCheckScript.Failure(2, bad + "(2,1): " + LocalCheckScript.Finding)
            : null;

        // Act
        var result = await check.Check();

        // Assert
        result.ExitCode.ShouldBe(2);
        result.ShouldReportLane("whitespace", "FAILED", "src/Core/Bad.cs", "dotnet format whitespace --folder src/Core");
        result.ShouldReportLane("build", "passed");
        result.ShouldReportLane("tests", "passed");
        result.Output.ShouldContain("Result: FAILED.", StringComparison.Ordinal);
        result.Error.Trim().ShouldBe("local-check failed: whitespace.");
    }

    [Fact]
    public async Task Bad_whitespace_in_a_real_folder_is_found_by_dotnet_format()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var check = LocalCheckScenario.CoreChange();
        check.Repository.WriteFile(".editorconfig", "root = true\n[*.cs]\nindent_style = space\nindent_size = 4\nend_of_line = lf\ninsert_final_newline = true\n");
        check.Repository.WriteFile("src/Core/Bad.cs", "class Bad\n{\n\tint x;   \n}\n");
        await GitCheckout.Init(check.Repository.Root, ct);

        // Act
        var result = await RepositoryToolInvocation.Run(check.Repository.Root, ["local-check"], GitCheckout.RealGitAndFormat(check.Processes), ct);

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        result.ShouldReportLane("whitespace", "FAILED", "src/Core/Bad.cs");
    }

    [Fact]
    public async Task A_missing_tool_skips_the_lane_with_its_reason_and_strict_turns_the_skip_into_a_failure()
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();
        check.Script.Fail = (_, arguments) => arguments is ["format", ..] ? "Failed to start dotnet: no absolute PATH directory contains it." : null;

        // Act
        var lenient = await check.Check();
        var strict = await check.Check("--strict");

        // Assert
        lenient.ShouldSucceed();
        lenient.ShouldReportLane("whitespace", "SKIPPED", "not installed");
        lenient.Output.ShouldContain("but some could not run", StringComparison.Ordinal);
        strict.ExitCode.ShouldBe(2);
        strict.Error.Trim().ShouldBe("local-check --strict failed because something could not run: whitespace.");
        strict.ShouldReportLane("whitespace", "SKIPPED");
    }

    [Fact]
    public async Task A_test_project_of_a_slice_with_a_service_is_listed_as_not_run_and_strict_fails_for_it()
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();
        check.Repository.AddProject("tests/Host/Host.csproj", """<Project />""");
        check.Repository.Configure("""
            [
              { "name": "library", "projects": [] },
              {
                "name": "hosted",
                "projects": ["tests/Core.Tests/Core.Tests.csproj"],
                "service": { "project": "tests/Host/Host.csproj", "readyFileVariable": "APP_READY_FILE", "valueVariables": ["APP_VALUE"] }
              }
            ]
            """);

        // Act
        var lenient = await check.Check();
        var strict = await check.Check("--strict");

        // Assert
        lenient.ShouldSucceed();
        lenient.Output.ShouldContain("Selected but not run:", StringComparison.Ordinal);
        lenient.Output.ShouldContain("Core.Tests: slice hosted needs a service that `run` starts", StringComparison.Ordinal);
        lenient.ShouldReportLane("tests", "SKIPPED");
        check.Processes.ShouldNotHaveRunTestProjects();
        strict.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task A_test_assembly_that_the_build_did_not_produce_is_reported_as_not_run()
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();
        File.Delete(LocalCheckScript.FullPath(check.Repository.Root, LocalCheckScript.TestAssembly));

        // Act
        var result = await check.Check("--strict");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Core.Tests: the built test assembly was not found at ", StringComparison.Ordinal);
        result.ShouldReportLane("tests", "SKIPPED");
    }

    [Fact]
    public async Task A_refused_socket_in_the_build_reports_the_sandbox_and_the_doctor_instead_of_the_stack_trace()
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();
        check.Script.Fail = (_, arguments) => arguments is ["build", ..]
            ? LocalCheckScript.Failure(1, "Unhandled exception. System.Net.Sockets.SocketException (13): Permission denied\n   at System.Net.Sockets.Socket.Bind")
            : null;

        // Act
        var result = await check.Check();

        // Assert
        result.ExitCode.ShouldBe(2);
        result.ShouldReportLane("build", "The sandbox blocks Unix domain sockets", "dotnet sandbox doctor");
        result.Output.ShouldNotContain("Socket.Bind", StringComparison.Ordinal);
        result.ShouldReportLane("tests", "SKIPPED", "build lane did not pass");
    }

    [Fact]
    public async Task A_failing_test_project_fails_the_tests_lane_and_exit_zero_tests_say_nothing_was_checked()
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();
        var host = LocalCheckScript.FullPath(check.Repository.Root, LocalCheckScript.TestHost);
        check.Script.Fail = (fileName, _) => fileName == host ? LocalCheckScript.Failure(8, "Zero tests ran") : null;

        // Act
        var result = await check.Check();

        // Assert
        result.ExitCode.ShouldBe(2);
        result.ShouldReportLane("tests", "FAILED", "no test ran (exit code 8)");
        result.Error.Trim().ShouldBe("local-check failed: tests.");
    }

    [Fact]
    public async Task A_test_assembly_without_a_host_runs_through_dotnet()
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();
        File.Delete(LocalCheckScript.FullPath(check.Repository.Root, LocalCheckScript.TestHost));

        // Act
        var result = await check.Check();

        // Assert
        result.ShouldSucceed();
        check.Processes.Commands.ShouldContain("dotnet " + LocalCheckScript.FullPath(check.Repository.Root, LocalCheckScript.TestAssembly) + " --progress off");
    }

    [Fact]
    public async Task A_change_that_selects_no_project_fails_because_it_would_check_nothing()
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();
        check.Script.Diff = "docs/guide.md\0";

        // Act
        var result = await check.Check();

        // Assert
        result.ShouldFail(2, "would check nothing");
        check.Processes.ShouldNotHaveStartedDotnet();
    }

    [Fact]
    public async Task Outside_a_git_work_tree_the_command_fails_before_it_runs_a_lane()
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();
        check.Script.InsideWorkTree = false;

        // Act
        var result = await check.Check();

        // Assert
        result.ShouldFail(2, "needs a Git work tree");
        check.Processes.ShouldNotHaveStartedDotnet();
    }

    [Fact]
    public async Task A_base_that_is_an_option_or_not_a_commit_is_refused()
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();
        check.Script.Fail = (_, arguments) => arguments is ["rev-parse", "--verify", ..] ? LocalCheckScript.Failure(1, string.Empty) : null;

        // Act
        var option = await check.Invoke(["local-check", "--base", "--upload-pack=x"]);
        var missing = await check.Invoke(["local-check", "--base", "nope"]);

        // Assert
        option.ExitCode.ShouldNotBe(0);
        missing.ShouldFail(2, "--base nope is not a commit");
    }

    [Fact]
    public async Task Without_a_base_every_test_project_is_selected()
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();

        // Act
        var result = await check.Invoke(["local-check"]);

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldContain("no --base revision", StringComparison.Ordinal);
        check.Processes.Commands.ShouldNotContain(static command => command.StartsWith("git diff", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Each_lane_is_timed_with_the_injected_clock_and_logged_in_the_selection_directory()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var check = LocalCheckScenario.CoreChange();
        var selection = Path.Combine(check.Repository.Root, "TestResults", "local-check");
        using var output = new InvariantStringWriter();

        // Act
        await new LocalCheckRunner(check.Processes.Machine(new SteppingTimeProvider())).Run(
            check.Repository.Root,
            selection,
            new LocalCheckOptions(null, "Debug", false, [], TimeSpan.FromMinutes(5)),
            output,
            TextWriter.Null,
            ct);

        // Assert
        LocalCheckReport.Lane(output.ToString(), "whitespace").ShouldContain("(2.0s)", StringComparison.Ordinal);
        LocalCheckReport.Lane(output.ToString(), "build").ShouldContain("(2.0s)", StringComparison.Ordinal);
        var log = await File.ReadAllTextAsync(Path.Combine(selection, "local-check-build.log"), ct);
        log.ShouldContain("restore --locked-mode and build", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Process_output_in_the_report_is_bounded_and_escaped()
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();
        var noisy = string.Join('\n', Enumerable.Range(0, 100).Select(static index => "line " + index + " \u001b[31mred"));
        check.Script.Fail = (_, arguments) => arguments is ["build", ..] ? LocalCheckScript.Failure(1, noisy) : null;

        // Act
        var result = await check.Check();

        // Assert
        result.ExitCode.ShouldBe(2);
        var build = LocalCheckReport.Lane(result.Output, "build");
        build.ShouldContain("line 99", StringComparison.Ordinal);
        build.ShouldNotContain("line 10 ", StringComparison.Ordinal);
        build.ShouldNotContain('\u001b'.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_lane_passing_fails_even_without_strict_and_the_report_says_nothing_was_checked()
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();
        check.Script.Fail = (fileName, arguments) => fileName == "dotnet" ? "Failed to start dotnet: no absolute PATH directory contains it." : null;

        // Act
        var result = await check.Check();

        // Assert
        result.ExitCode.ShouldBe(2);
        result.ShouldReportLane("whitespace", "SKIPPED");
        result.ShouldReportLane("build", "SKIPPED");
        result.ShouldReportLane("tests", "SKIPPED");
        result.Output.ShouldContain("No lane passed, so nothing was checked.", StringComparison.Ordinal);
        result.Output.ShouldNotContain("the lanes that ran passed", StringComparison.Ordinal);
        result.Error.Trim().ShouldBe("local-check checked nothing: no lane passed.");
    }

    [Theory]
    [InlineData("""[{ "name": "hosted", "projects": ["tests/Core.Tests/Core.Tests.csproj"], "openApi": ["docs"] }]""", "generated OpenAPI documents")]
    [InlineData("""[{ "name": "hosted", "projects": ["tests/Core.Tests/Core.Tests.csproj"], "playwright": { "project": "tests/Core.Tests/Core.Tests.csproj", "browsers": ["chromium"] } }]""", "Playwright browsers")]
    public async Task A_test_project_of_a_slice_that_needs_OpenApi_documents_or_browsers_is_not_run(string slices, string needs)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var check = LocalCheckScenario.CoreChange();
        check.Repository.Configure(slices, defaultSlice: null);
        var configured = await File.ReadAllTextAsync(Path.Combine(check.Repository.Root, ".config/sharedkernel-ci.json"), ct);
        check.Repository.WriteFile(
            ".config/sharedkernel-ci.json",
            configured.TrimEnd().TrimEnd('}')
                + ",\n  \"openApi\": [{ \"name\": \"docs\", \"project\": \"src/Core/Core.csproj\", \"generateProperty\": \"Gen\", \"refreshProperty\": \"Ref\" }]\n}\n");

        // Act
        var result = await check.Check();

        // Assert
        result.Output.ShouldContain("Core.Tests: slice hosted needs " + needs + ", which `run` provides.", StringComparison.Ordinal);
        check.Processes.ShouldNotHaveRunTestProjects();
        result.ShouldSucceed();
    }

    [Fact]
    public async Task A_child_process_past_the_timeout_fails_its_lane_as_timed_out()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var check = LocalCheckScenario.CoreChange();
        var processes = new ProcessLog(async (fileName, arguments, token) =>
        {
            if (arguments is ["build", ..])
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }

            return await check.Script.Respond(fileName, arguments, token);
        });
        var selection = Path.Combine(check.Repository.Root, "TestResults", "local-check");

        // Act
        var run = async () => await new LocalCheckRunner(processes.Machine()).Run(
            check.Repository.Root,
            selection,
            new LocalCheckOptions(null, "Debug", false, [], TimeSpan.FromMilliseconds(200)),
            TextWriter.Null,
            TextWriter.Null,
            ct);
        var thrown = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        thrown.Message.ShouldBe("local-check failed: build.");
        var log = await File.ReadAllTextAsync(Path.Combine(selection, "local-check-build.log"), ct);
        log.ShouldContain("timed out after 0.2 seconds", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_test_project_with_an_empty_target_path_is_reported_as_multi_target_and_not_run()
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();
        check.Script.Evaluation = string.Empty;

        // Act
        var result = await check.Check("--strict");

        // Assert
        result.Output.ShouldContain("Core.Tests: multi-target project: not supported, set a single target", StringComparison.Ordinal);
        result.Output.ShouldNotContain("was not found at", StringComparison.Ordinal);
        result.ExitCode.ShouldBe(2);
    }

    [Theory]
    [InlineData("untracked", "", "src/Core/New.cs\0")]
    [InlineData("tracked", "src/Core/Changed.cs\0", "")]
    public async Task An_untracked_or_a_tracked_modified_file_of_the_working_tree_selects_and_runs_the_tests(string kind, string workingDiff, string untracked)
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();
        check.Script.Diff = string.Empty;
        check.Script.WorkingDiff = workingDiff;
        check.Script.Untracked = untracked;

        // Act
        var result = await check.Check();

        // Assert
        result.ShouldSucceed(kind);
        result.Output.ShouldContain(".cs: owned by src/Core/Core.csproj.", StringComparison.Ordinal);
        check.Processes.Commands.ShouldContain(command => command.EndsWith(Path.GetFileName(LocalCheckScript.TestHost) + " --progress off", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("modified")]
    [InlineData("untracked")]
    public async Task In_a_real_checkout_a_modified_or_an_untracked_file_selects_the_tests_that_the_commit_alone_does_not(string kind)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var check = LocalCheckScenario.CoreChange();
        check.Repository.WriteFile(".gitignore", "TestResults/\nbin/\n");
        check.Repository.WriteFile("src/Core/Existing.cs", "class Existing\n{\n}\n");
        await GitCheckout.Init(check.Repository.Root, ct);
        await GitCheckout.CommitAll(check.Repository.Root, ct);
        check.Repository.WriteFile(kind == "modified" ? "src/Core/Existing.cs" : "src/Core/New.cs", "class Changed\n{\n}\n");

        // Act
        var result = await RepositoryToolInvocation.Run(check.Repository.Root, ["local-check", "--base", "HEAD"], GitCheckout.RealGit(check.Processes), ct);

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldContain(kind == "modified" ? "src/Core/Existing.cs: owned by" : "src/Core/New.cs: owned by", StringComparison.Ordinal);
        check.Processes.Commands.ShouldContain(command => command.EndsWith(Path.GetFileName(LocalCheckScript.TestHost) + " --progress off", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("-1", false)]
    [InlineData("1441", false)]
    [InlineData("1", true)]
    [InlineData("1440", true)]
    public async Task The_timeout_option_accepts_one_to_1440_minutes(string minutes, bool accepted)
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();

        // Act
        var result = await check.Check("--timeout-minutes", minutes);

        // Assert
        if (accepted)
        {
            result.ShouldSucceed();
        }
        else
        {
            result.ShouldFail(1, "--timeout-minutes requires 1 to 1440.");
        }
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1.5")]
    [InlineData("99999999999")]
    [InlineData(null)]
    public async Task A_timeout_that_is_not_a_whole_number_is_a_parse_error(string? minutes)
    {
        // Arrange
        using var check = LocalCheckScenario.CoreChange();

        // Act
        string[] arguments = minutes is null ? LocalCheckReport.Check("--timeout-minutes") : LocalCheckReport.Check("--timeout-minutes", minutes);
        var result = await check.Invoke(arguments);

        // Assert
        result.ExitCode.ShouldBe(1, "A missing value or one that is not a number is reported as a parse error, not thrown.");
        result.Error.ShouldContain(minutes is null ? "--timeout-minutes" : "'" + minutes + "'", StringComparison.Ordinal);
        result.Error.ShouldContain("--timeout-minutes", StringComparison.Ordinal);
        check.Processes.Calls.ShouldBeEmpty();
    }
}
