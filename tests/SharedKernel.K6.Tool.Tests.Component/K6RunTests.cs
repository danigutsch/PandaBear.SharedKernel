using System.Runtime.Versioning;

namespace SharedKernel.K6.Tool.Tests.Component;

/// <summary>Tests running k6 locally and in a container.</summary>
[Trait(TestTraitNames.ScopeName, "component")]
public sealed class K6RunTests
{
    [UnixFact]
    public async Task Local_k6_receives_the_controlled_arguments_and_its_exit_code_is_returned()
    {
        // Arrange
        using var repository = new K6TestRepository();
        var k6 = repository.AddFake("k6", exitCode: 99);
        repository.SetEnvironment("APP_BASE_URL", "http://localhost:5000/");
        repository.SetEnvironment("APP_PROFILE", "load");

        // Act
        var exitCode = await repository.Invoke(["run", "--scenario", "smoke", "--", "--vus", "2"], TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(99);
        var run = repository.RunDirectories().ShouldHaveSingleItem();
        Path.GetFileName(run).ShouldMatch(@"\Asmoke-\d{8}T\d{6}Z-[0-9a-f]{8}\z");
        k6.Arguments().ShouldBe(
        [
            "run",
            "--no-usage-report",
            "--summary-export",
            Path.Combine(run, "k6-summary.json"),
            "-e",
            "APP_BASE_URL=http://localhost:5000",
            "-e",
            "K6_NO_USAGE_REPORT=true",
            "-e",
            "APP_PROFILE=load",
            "--vus",
            "2",
            Path.Combine(repository.Root, "perf", "k6", "scenarios", "smoke.js"),
        ]);
        repository.Error.ToString().ShouldBe("Results: perf/results/" + Path.GetFileName(run) + "\n");
        repository.Output.ToString().ShouldBe(string.Empty);
    }

    [UnixFact]
    public async Task Local_k6_runs_with_a_minimal_environment()
    {
        // Arrange
        using var repository = new K6TestRepository();
        var k6 = repository.AddFake("k6");
        repository.SetEnvironment("APP_BASE_URL", "http://127.0.0.1:5000");

        // Act
        var exitCode = await repository.Invoke(["run", "--scenario", "smoke"], TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(0);
        k6.Environment().Where(static line => !line.StartsWith("PWD=", StringComparison.Ordinal) && !line.StartsWith("SHLVL=", StringComparison.Ordinal) && !line.StartsWith("_=", StringComparison.Ordinal))
            .ShouldBe([]);
    }

    [UnixFact]
    public async Task A_secret_reaches_local_k6_only_through_its_environment()
    {
        // Arrange
        using var repository = new K6TestRepository(K6TestRepository.SecretConfiguration);
        var k6 = repository.AddFake("k6");
        repository.SetEnvironment("APP_BASE_URL", "http://localhost:5000");
        repository.SetEnvironment("HOST_CLIENT_SECRET", "s3cr3t-value");

        // Act
        var exitCode = await repository.Invoke(["run", "--scenario", "smoke"], TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(0);
        k6.Environment().ShouldContain("APP_CLIENT_SECRET=s3cr3t-value");
        k6.Arguments().ShouldContain("--include-system-env-vars");
        k6.Arguments().ShouldNotContain(static argument => argument.Contains("s3cr3t-value", StringComparison.Ordinal));
        repository.Output.ToString().ShouldNotContain("s3cr3t-value", StringComparison.Ordinal);
        repository.Error.ToString().ShouldNotContain("s3cr3t-value", StringComparison.Ordinal);
        Directory.EnumerateFiles(repository.ResultsDirectory, "*", SearchOption.AllDirectories)
            .Where(static file => File.ReadAllText(file).Contains("s3cr3t-value", StringComparison.Ordinal))
            .ShouldBe([]);
    }

    [UnixFact]
    public async Task A_secret_reaches_the_container_engine_only_through_a_deleted_env_file()
    {
        // Arrange
        using var repository = new K6TestRepository(K6TestRepository.SecretConfiguration);
        var engine = repository.AddFake("podman", body: K6TestRepository.WritesContainerSummary);
        repository.SetEnvironment("APP_BASE_URL", "http://localhost:5000");
        repository.SetEnvironment("HOST_CLIENT_SECRET", "s3cr3t-value");

        // Act
        var exitCode = await repository.Invoke(["run", "--scenario", "smoke", "--container"], TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(0);
        var arguments = engine.Arguments();
        var file = arguments[Array.IndexOf(arguments, "--env-file") + 1];
        File.Exists(file).ShouldBeFalse();
        arguments.ShouldNotContain(static argument => argument.Contains("s3cr3t-value", StringComparison.Ordinal));
        engine.Environment().ShouldNotContain(static line => line.Contains("s3cr3t-value", StringComparison.Ordinal));
        repository.Error.ToString().ShouldNotContain("s3cr3t-value", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_missing_secret_variable_fails_with_exit_code_2_without_starting_k6()
    {
        // Arrange
        using var repository = new K6TestRepository(K6TestRepository.SecretConfiguration);
        var k6 = repository.AddFake("k6");
        repository.SetEnvironment("APP_BASE_URL", "http://localhost:5000");

        // Act
        var exitCode = await repository.Invoke(["run", "--scenario", "smoke"], TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(2);
        repository.Error.ToString().ShouldBe("HOST_CLIENT_SECRET is required: it holds the secret APP_CLIENT_SECRET of scenario smoke.\n");
        repository.RunDirectories().ShouldBe([]);
        k6.Started.ShouldBeFalse();
    }

    [UnixTheory]
    [InlineData("podman", new string[0])]
    [InlineData("docker", new[] { "--add-host", "host.docker.internal:host-gateway" })]
    public async Task Container_runs_mount_the_scripts_read_only_and_reach_the_target_through_the_host_alias(string engine, string[] hostArguments)
    {
        // Arrange
        using var repository = new K6TestRepository(K6TestRepository.DefaultConfiguration.Replace("\"podman\"", "\"" + engine + "\"", StringComparison.Ordinal));
        var fake = repository.AddFake(engine, exitCode: 7);
        repository.SetEnvironment("APP_BASE_URL", "http://localhost:5000");
        repository.SetEnvironment("APP_VUS", "3");

        // Act
        var exitCode = await repository.Invoke(["run", "--scenario", "smoke", "--container", "--", "--duration", "5s"], TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(7);
        var run = repository.RunDirectories().ShouldHaveSingleItem();
        var arguments = fake.Arguments();
        arguments[4].ShouldMatch(@"\Asharedkernel-k6-[0-9a-f]{32}\z");

        // WHY: The helper library is extracted to a per-user, content-addressed directory, so its path is checked by shape and content.
        var library = arguments.Where(static argument => argument.EndsWith(",target=/k6lib,readonly", StringComparison.Ordinal)).ShouldHaveSingleItem();
        library.ShouldStartWith("type=bind,source=", StringComparison.Ordinal);
        File.Exists(Path.Combine(library["type=bind,source=".Length..^",target=/k6lib,readonly".Length], "auth.js")).ShouldBeTrue();
        arguments.ShouldBe(
        [
            "run",
            "--rm",
            "--pull=never",
            "--name",
            arguments[4],
            .. hostArguments,
            "--mount",
            "type=bind,source=" + Path.Combine(repository.Root, "perf", "k6") + ",target=/k6,readonly",
            "--mount",
            "type=bind,source=" + run + ",target=/results",
            "--mount",
            library,
            "-w",
            "/k6",
            K6TestRepository.Image,
            "run",
            "--no-usage-report",
            "--summary-export",
            "/results/k6-summary.json",
            "-e",
            "APP_BASE_URL=http://host.docker.internal:5000",
            "-e",
            "K6_NO_USAGE_REPORT=true",
            "-e",
            "APP_VUS=3",
            "--duration",
            "5s",
            "/k6/scenarios/smoke.js",
        ]);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Container_runs_create_a_results_directory_that_the_container_user_can_write()
    {
        // Arrange
        using var repository = new K6TestRepository();
        repository.AddFake("podman", body: K6TestRepository.WritesContainerSummary);
        repository.SetEnvironment("APP_BASE_URL", "http://localhost:5000");

        // Act
        var exitCode = await repository.Invoke(["run", "--scenario", "smoke", "--container"], TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(0);
        var run = repository.RunDirectories().ShouldHaveSingleItem();
        File.GetUnixFileMode(run).ShouldBe(
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
            | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute
            | UnixFileMode.StickyBit);
        File.GetUnixFileMode(repository.ResultsDirectory).HasFlag(UnixFileMode.OtherWrite).ShouldBeFalse();
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Local_runs_leave_the_mode_of_the_results_directory_alone()
    {
        // Arrange
        using var repository = new K6TestRepository();
        repository.AddFake("k6");
        repository.SetEnvironment("APP_BASE_URL", "http://localhost:5000");

        // Act
        var exitCode = await repository.Invoke(["run", "--scenario", "smoke"], TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(0);
        var mode = File.GetUnixFileMode(repository.RunDirectories().ShouldHaveSingleItem());
        mode.HasFlag(UnixFileMode.OtherWrite).ShouldBeFalse();
        mode.HasFlag(UnixFileMode.StickyBit).ShouldBeFalse();
    }

    [UnixFact]
    public async Task A_container_run_that_exits_0_without_a_summary_fails()
    {
        // Arrange
        using var repository = new K6TestRepository();
        repository.AddFake("podman");
        repository.SetEnvironment("APP_BASE_URL", "http://localhost:5000");

        // Act
        var exitCode = await repository.Invoke(["run", "--scenario", "smoke", "--container"], TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(2);
        repository.Error.ToString().ShouldContain("exited 0 but wrote no k6-summary.json", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task The_image_option_replaces_the_configured_image()
    {
        // Arrange
        using var repository = new K6TestRepository();
        var podman = repository.AddFake("podman", body: K6TestRepository.WritesContainerSummary);
        repository.SetEnvironment("APP_BASE_URL", "http://localhost:5000");
        const string image = "mirror.example/k6@sha256:fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";

        // Act
        var exitCode = await repository.Invoke(["run", "--scenario", "smoke", "--container", "--image", image], TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(0);
        podman.Arguments().ShouldContain(image);
        podman.Arguments().ShouldNotContain(K6TestRepository.Image);
    }

    [Theory]
    [InlineData(null, "APP_BASE_URL is required.")]
    [InlineData("https://example.com", "APP_BASE_URL must target a loopback host such as localhost, 127.0.0.1, or [::1] unless --allow-external-target is passed.")]
    public async Task Targets_are_validated_before_k6_starts(string? target, string message)
    {
        // Arrange
        using var repository = new K6TestRepository();
        repository.SetExecutable("k6", "/nonexistent/k6");
        repository.SetEnvironment("APP_BASE_URL", target);

        // Act
        var exitCode = await repository.Invoke(["run", "--scenario", "smoke"], TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(2);
        repository.Error.ToString().ShouldBe(message + "\n");
        repository.RunDirectories().ShouldBe([]);
    }

    [UnixFact]
    public async Task External_targets_run_when_allowed()
    {
        // Arrange
        using var repository = new K6TestRepository();
        var k6 = repository.AddFake("k6");
        repository.SetEnvironment("APP_BASE_URL", "https://staging.example");

        // Act
        var exitCode = await repository.Invoke(["run", "--scenario", "smoke", "--allow-external-target"], TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(0);
        k6.Arguments().ShouldContain("APP_BASE_URL=https://staging.example");
    }

    [Fact]
    public async Task Blocked_k6_arguments_fail_before_k6_starts()
    {
        // Arrange
        using var repository = new K6TestRepository();
        repository.SetExecutable("k6", "/nonexistent/k6");
        repository.SetEnvironment("APP_BASE_URL", "http://localhost:5000");

        // Act
        var exitCode = await repository.Invoke(["run", "--scenario", "smoke", "--", "-e", "APP_PROFILE=stress"], TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(2);
        repository.Error.ToString().ShouldBe("-e and --env cannot set APP_PROFILE, which the tool sets from the scenario configuration.\n");
        repository.RunDirectories().ShouldBe([]);
    }

    [Theory]
    [InlineData("k6", new string[0])]
    [InlineData("podman", new[] { "--container" })]
    public async Task A_missing_runner_fails(string runner, string[] options)
    {
        // Arrange
        using var repository = new K6TestRepository();
        repository.SetEnvironment("APP_BASE_URL", "http://localhost:5000");

        // Act
        var exitCode = await repository.Invoke(["run", "--scenario", "smoke", .. options], TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(2);
        repository.Error.ToString().ShouldBe(runner + " was not found in an absolute PATH directory.\n");
    }

    [Fact]
    public async Task A_k6_that_cannot_start_exits_2_with_the_operating_system_reason()
    {
        // Arrange
        using var repository = new K6TestRepository();
        var missing = Path.Combine(repository.Root, "missing", "k6");
        repository.SetExecutable("k6", missing);
        repository.SetEnvironment("APP_BASE_URL", "http://localhost:5000");

        // Act
        var exitCode = await repository.Invoke(["run", "--scenario", "smoke"], TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(2);
        repository.Error.ToString().ShouldContain("\nFailed to start " + missing + ": ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_script_fails()
    {
        // Arrange
        using var repository = new K6TestRepository();
        repository.SetExecutable("k6", "/nonexistent/k6");
        repository.SetEnvironment("APP_BASE_URL", "http://localhost:5000");
        File.Delete(Path.Combine(repository.Root, "perf", "k6", "scenarios", "smoke.js"));

        // Act
        var exitCode = await repository.Invoke(["run", "--scenario", "smoke"], TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(2);
        repository.Error.ToString().ShouldBe("The script perf/k6/scenarios/smoke.js of scenario smoke does not exist.\n");
    }

    [UnixFact]
    public async Task A_symbolic_link_in_the_results_directory_fails()
    {
        // Arrange
        using var repository = new K6TestRepository();
        using var outside = new TemporaryDirectory();
        repository.SetExecutable("k6", "/nonexistent/k6");
        repository.SetEnvironment("APP_BASE_URL", "http://localhost:5000");
        File.CreateSymbolicLink(repository.ResultsDirectory, outside.Path);

        // Act
        var exitCode = await repository.Invoke(["run", "--scenario", "smoke"], TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(2);
        repository.Error.ToString().ShouldBe("perf/results: Symbolic links are not followed in repository paths.\n");
        Directory.GetFileSystemEntries(outside.Path).ShouldBe([]);
    }

    [UnixFact]
    public async Task Cancellation_kills_k6_and_exits_1()
    {
        // Arrange
        using var repository = new K6TestRepository();
        var k6 = repository.AddFake("k6", body: "exec /bin/sleep 300");
        repository.SetEnvironment("APP_BASE_URL", "http://localhost:5000");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var watchdog = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        watchdog.CancelAfter(TimeSpan.FromSeconds(30));

        // Act
        var run = repository.Invoke(["run", "--scenario", "smoke"], cancellation.Token);
        while (!File.Exists(k6.EnvironmentPath) && !run.IsCompleted)
        {
            await Task.Delay(20, watchdog.Token);
        }

        var processId = k6.ProcessId();
        await cancellation.CancelAsync();
        var exitCode = await run;

        // Assert
        exitCode.ShouldBe(1);
        ProcessState.IsRunning(processId).ShouldBeFalse();
    }
}
