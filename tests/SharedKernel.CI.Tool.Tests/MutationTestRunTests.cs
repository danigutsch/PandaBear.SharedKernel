using System.Runtime.Versioning;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Guards the <c>run-mutation-tests</c> command, which installs the pinned Stryker version and runs each configured Stryker file.</summary>
[TestScope(TestScope.Component)]
public sealed class MutationTestRunTests : IDisposable
{
    private const string DomainConfig = "tests/Core.Tests/stryker-domain.json";

    private const string FailingConfig = "tests/Core.Tests/stryker-failing.json";

    private const string OtherConfig = "tests/Other.Tests/stryker-config.json";

    private readonly RepositoryTestScope scope = new();

    private string ToolPath => Path.Combine(scope.Root, "TestResults", "tools", "dotnet-stryker", "4.15.0");

    private string Stryker => Path.Combine(ToolPath, OperatingSystem.IsWindows() ? "dotnet-stryker.exe" : "dotnet-stryker");

    [Fact]
    public async Task Each_config_runs_in_order_from_its_directory_after_the_pinned_version_installs_into_the_scratch_tool_path()
    {
        // Arrange
        scope.ConfigureMutation(DomainConfig, OtherConfig);
        var processes = new ProcessLog((fileName, arguments, _) =>
        {
            if (fileName == "dotnet")
            {
                scope.WriteFile(Path.GetRelativePath(scope.Root, Stryker), "shim");
            }

            return Task.FromResult(fileName == Stryker ? "mutation score " + arguments[^1] : string.Empty);
        });

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["run-mutation-tests"], processes.Run, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldSucceed();
        processes.Commands.ShouldBe(
        [
            "dotnet tool install dotnet-stryker --version 4.15.0 --tool-path " + ToolPath,
            Stryker + " --config-file stryker-domain.json",
            Stryker + " --config-file stryker-config.json",
        ]);
        processes.Calls.Select(static call => call.WorkingDirectory).ShouldBe(
        [
            scope.Root,
            Path.Combine(scope.Root, "tests", "Core.Tests"),
            Path.Combine(scope.Root, "tests", "Other.Tests"),
        ]);
        result.Output.ShouldContain("==> " + DomainConfig + "\n", StringComparison.Ordinal);
        result.Output.ShouldContain("==> " + OtherConfig + "\n", StringComparison.Ordinal);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task The_output_of_a_run_that_fails_reaches_standard_output()
    {
        // Arrange
        scope.ConfigureMutation(FailingConfig);
        FakeExecutable.WriteScript(Stryker, """
            echo "tested 1 of 2 mutants"
            exit 3
            """);

        // Act
        var result = await CiToolProcess.Run(scope.Root, ["run-mutation-tests"], new Dictionary<string, string?>(), TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(2, result.Error);
        result.Output.ShouldContain("tested 1 of 2 mutants", StringComparison.Ordinal, "A run that fails or is stopped still shows how far it came.");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Real_processes_reuse_the_installed_version_and_stop_at_the_first_failing_config()
    {
        // Arrange
        scope.ConfigureMutation(DomainConfig, FailingConfig, OtherConfig);
        var log = Path.Combine(scope.Root, "processes.log");
        var fakeBin = Path.Combine(scope.Root, "fake-bin");

        // WHY: The fake dotnet installs a fake dotnet-stryker that fails for the failing config.
        FakeExecutable.WriteScript(Path.Combine(fakeBin, "dotnet"), """
            printf '%s|dotnet %s\n' "$PWD" "$*" >> "$FAKE_LOG"
            [ "$1 $2 $3 $4 $5 $6" = "tool install dotnet-stryker --version 4.15.0 --tool-path" ] || exit 9
            mkdir -p "$7"
            cat > "$7/dotnet-stryker" <<'EOF'
            #!/bin/sh
            printf '%s|dotnet-stryker %s\n' "$PWD" "$*" >> "$FAKE_LOG"
            echo "mutation score $2"
            [ "$2" != "stryker-failing.json" ] || exit 3
            EOF
            chmod +x "$7/dotnet-stryker"
            """);
        var environment = new Dictionary<string, string?>
        {
            ["FAKE_LOG"] = log,
            ["PATH"] = fakeBin + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
        };
        var ct = TestContext.Current.CancellationToken;

        // Act
        var first = await CiToolProcess.Run(scope.Root, ["run-mutation-tests"], environment, ct);
        var firstLog = await File.ReadAllLinesAsync(log, ct);
        File.Delete(log);
        var second = await CiToolProcess.Run(scope.Root, ["run-mutation-tests"], environment, ct);
        var secondLog = await File.ReadAllLinesAsync(log, ct);

        // Assert
        var core = Path.Combine(scope.Root, "tests", "Core.Tests");
        string[] strykerRuns =
        [
            core + "|dotnet-stryker --config-file stryker-domain.json",
            core + "|dotnet-stryker --config-file stryker-failing.json",
        ];
        first.ExitCode.ShouldBe(2, first.Error);
        firstLog.ShouldBe([scope.Root + "|dotnet tool install dotnet-stryker --version 4.15.0 --tool-path " + ToolPath, .. strykerRuns]);
        first.Output.ShouldMatch("==> " + DomainConfig + @"\n\[\d\d:\d\d:\d\d\] mutation score stryker-domain\.json\n");
        first.Output.ShouldNotContain(OtherConfig, StringComparison.Ordinal);
        first.Error.ShouldContain("Command failed (3): " + Stryker + " --config-file stryker-failing.json", StringComparison.Ordinal);
        first.Error.ShouldContain("mutation score stryker-failing.json", StringComparison.Ordinal);
        second.ExitCode.ShouldBe(2, second.Error);
        secondLog.ShouldBe(strykerRuns, "The installed version is reused, so dotnet does not run again.");
    }

    [Fact]
    public async Task The_config_option_runs_only_the_listed_entry_it_names()
    {
        // Arrange
        scope.ConfigureMutation(DomainConfig, OtherConfig);
        var processes = new ProcessLog((fileName, arguments, _) =>
        {
            if (fileName == "dotnet")
            {
                scope.WriteFile(Path.GetRelativePath(scope.Root, Stryker), "shim");
            }

            return Task.FromResult(fileName == Stryker ? "mutation score " + arguments[^1] : string.Empty);
        });

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["run-mutation-tests", "--config", OtherConfig], processes.Run, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldSucceed();
        processes.Commands.ShouldBe(
        [
            "dotnet tool install dotnet-stryker --version 4.15.0 --tool-path " + ToolPath,
            Stryker + " --config-file stryker-config.json",
        ]);
        result.Output.ShouldContain("==> " + OtherConfig + "\n", StringComparison.Ordinal);
        result.Output.ShouldNotContain(DomainConfig, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_config_option_that_is_not_a_listed_entry_fails_before_anything_runs()
    {
        // Arrange
        scope.ConfigureMutation(DomainConfig);
        scope.WriteFile(OtherConfig, "{}");
        var processes = new ProcessLog();

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["run-mutation-tests", "--config", OtherConfig], processes.Run, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(2, ".config/sharedkernel-ci.json: --config names " + OtherConfig + ", which is not in $.mutation.configFiles.");
        processes.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_blank_config_option_is_a_command_line_error()
    {
        // Arrange
        scope.ConfigureMutation(DomainConfig);
        var processes = new ProcessLog();

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["run-mutation-tests", "--config", " "], processes.Run, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(1, "--config requires a path.");
        processes.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_shard_runs_its_config_with_only_the_source_files_of_the_shard()
    {
        // Arrange
        scope.ConfigureMutationShards(DomainConfig);
        var processes = new ProcessLog((fileName, _, _) =>
        {
            if (fileName == "dotnet")
            {
                scope.WriteFile(Path.GetRelativePath(scope.Root, Stryker), "shim");
            }

            return Task.FromResult(string.Empty);
        });

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Root, ["run-mutation-tests", "--config", DomainConfig, "--shard", "2/2"], processes.Run, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldSucceed();
        processes.Commands.ShouldBe(
        [
            "dotnet tool install dotnet-stryker --version 4.15.0 --tool-path " + ToolPath,
            Stryker + " --config-file stryker-domain.json --mutate B.cs --mutate Sub/C.cs",
        ]);
        result.Output.ShouldContain("==> " + DomainConfig + " (shard 2/2)", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("3/3", "--shard names 3/3, but tests/Core.Tests/stryker-domain.json has 2 shards. plan-mutation-tests lists them.")]
    [InlineData("0/2", "--shard must be <index>/<count>, such as 2/9, with the index from 1 to the count.")]
    [InlineData("first", "--shard must be <index>/<count>, such as 2/9, with the index from 1 to the count.")]
    public async Task A_shard_that_the_config_does_not_have_fails_before_anything_runs(string shard, string error)
    {
        // Arrange
        scope.ConfigureMutationShards(DomainConfig);
        var processes = new ProcessLog();

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Root, ["run-mutation-tests", "--config", DomainConfig, "--shard", shard], processes.Run, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(2, error);
        processes.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_shard_of_a_config_that_is_not_split_fails_before_anything_runs()
    {
        // Arrange
        scope.ConfigureMutation(DomainConfig);
        var processes = new ProcessLog();

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Root, ["run-mutation-tests", "--config", DomainConfig, "--shard", "1/2"], processes.Run, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(2, "--shard names 1/2, but tests/Core.Tests/stryker-domain.json has no shards. plan-mutation-tests lists them.");
        processes.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_shard_needs_the_config_it_belongs_to()
    {
        // Arrange
        scope.ConfigureMutationShards(DomainConfig);
        var processes = new ProcessLog();

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["run-mutation-tests", "--shard", "1/2"], processes.Run, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(2, "--shard requires --config.");
        processes.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_config_file_fails_before_anything_runs()
    {
        // Arrange
        scope.ConfigureMutation(DomainConfig, OtherConfig);
        File.Delete(Path.Combine(scope.Root, OtherConfig));
        var processes = new ProcessLog();

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["run-mutation-tests"], processes.Run, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(2, ".config/sharedkernel-ci.json: $.mutation.configFiles[1] names " + OtherConfig + ", which does not exist.");
        processes.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_configuration_without_a_mutation_section_fails()
    {
        // Arrange
        var processes = new ProcessLog();

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["run-mutation-tests"], processes.Run, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(2, ".config/sharedkernel-ci.json: $.mutation is required by run-mutation-tests.");
        processes.Calls.ShouldBeEmpty();
    }

    /// <inheritdoc />
    public void Dispose() => scope.Dispose();
}
