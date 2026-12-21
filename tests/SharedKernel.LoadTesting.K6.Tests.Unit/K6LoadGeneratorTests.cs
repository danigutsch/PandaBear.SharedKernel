using System.ComponentModel;

namespace SharedKernel.LoadTesting.K6.Tests.Unit;

/// <summary>Tests how the k6 generator starts k6 and the container engine, through a scripted process runner.</summary>
public sealed class K6LoadGeneratorTests
{
    private const string Image = "grafana/k6:1.0.0@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    [Fact]
    public async Task Local_k6_exports_the_summary_receives_the_variables_and_keeps_only_platform_variables()
    {
        // Arrange
        using var workspace = new K6RunWorkspace();
        var runner = ScriptedProcessRunner.AnswersInOrder(ProcessAnswers.Exit(99));
        var run = workspace.Run(environment: new Dictionary<string, string>(StringComparer.Ordinal) { ["PATHEXT"] = ".EXE", ["GH_TOKEN"] = "secret", ["FORGEJO_TOKEN"] = "secret", ["HOME"] = "/home/user" });

        // Act
        var exitCode = await new K6LoadGenerator(runner).Run(run, TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(99);
        var startInfo = runner.Runs.ShouldHaveSingleItem().StartInfo;
        startInfo.FileName.ShouldBe("/usr/bin/k6");
        startInfo.WorkingDirectory.ShouldBe(workspace.Root);
        startInfo.ArgumentList.ShouldBe(
        [
            "run",
            "--no-usage-report",
            "--summary-export",
            Path.Combine(run.RunDirectory, "k6-summary.json"),
            "-e",
            "APP_BASE_URL=http://localhost:5000",
            "-e",
            "K6_NO_USAGE_REPORT=true",
            "--vus",
            "2",
            run.ScriptPath,
        ]);
        startInfo.Environment.Keys.ShouldBe(["PATHEXT"]);
    }

    [Fact]
    public async Task Local_k6_receives_a_secret_through_its_environment_and_never_on_the_command_line()
    {
        // Arrange
        using var workspace = new K6RunWorkspace();
        var runner = ScriptedProcessRunner.AnswersInOrder(ProcessAnswers.Exit(0));
        var run = workspace.Run(environment: new Dictionary<string, string>(StringComparer.Ordinal) { ["PATHEXT"] = ".EXE" }, secrets: [new("APP_CLIENT_SECRET", "s3cr3t-value")]);

        // Act
        await new K6LoadGenerator(runner).Run(run, TestContext.Current.CancellationToken);

        // Assert
        var startInfo = runner.Runs.ShouldHaveSingleItem().StartInfo;
        startInfo.Environment["APP_CLIENT_SECRET"].ShouldBe("s3cr3t-value");
        startInfo.Environment.Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe(["APP_CLIENT_SECRET", "PATHEXT"]);
        startInfo.ArgumentList.ShouldContain("--include-system-env-vars");
        startInfo.ArgumentList.ShouldNotContain(static argument => argument.Contains("s3cr3t-value", StringComparison.Ordinal));
        startInfo.Arguments.ShouldNotContain("s3cr3t-value", StringComparison.Ordinal);
        run.Error.ToString().ShouldNotContain("s3cr3t-value", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Container_k6_receives_a_secret_through_a_private_env_file_that_is_deleted_afterwards()
    {
        // Arrange
        using var workspace = new K6RunWorkspace();
        string? content = null;
        UnixFileMode? mode = null;
        var runner = ScriptedProcessRunner.AnswersInOrder((startInfo, ct) =>
        {
            var file = startInfo.ArgumentList[startInfo.ArgumentList.ToList().IndexOf("--env-file") + 1];
            content = File.ReadAllText(file);
            mode = OperatingSystem.IsWindows() ? null : File.GetUnixFileMode(file);
            return K6RunWorkspace.WritesSummary(0)(startInfo, ct);
        });
        var run = workspace.Run(new LoadTestContainer("podman", Image), "/usr/bin/podman", secrets: [new("APP_CLIENT_SECRET", "s3cr3t-value")]);

        // Act
        await new K6LoadGenerator(runner).Run(run, TestContext.Current.CancellationToken);

        // Assert
        var startInfo = runner.Runs.ShouldHaveSingleItem().StartInfo;
        var arguments = startInfo.ArgumentList.ToArray();
        var file = arguments[Array.IndexOf(arguments, "--env-file") + 1];
        content.ShouldBe("APP_CLIENT_SECRET=s3cr3t-value\n");
        if (mode is { } actualMode)
        {
            actualMode.ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.Exists(file).ShouldBeFalse();
        Directory.Exists(Path.GetDirectoryName(file)).ShouldBeFalse();
        arguments.ShouldNotContain(static argument => argument.Contains("s3cr3t-value", StringComparison.Ordinal));
        startInfo.Environment.ContainsKey("APP_CLIENT_SECRET").ShouldBeFalse();
        arguments.ShouldContain("--include-system-env-vars");
        Array.LastIndexOf(arguments, "--include-system-env-vars").ShouldBeGreaterThan(Array.IndexOf(arguments, Image));
        Array.IndexOf(arguments, "--env-file").ShouldBeLessThan(Array.IndexOf(arguments, Image));
        run.Error.ToString().ShouldNotContain("s3cr3t-value", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_secret_with_a_line_break_fails_without_the_value_and_starts_nothing()
    {
        // Arrange
        using var workspace = new K6RunWorkspace();
        var runner = ScriptedProcessRunner.AnswersInOrder(K6RunWorkspace.WritesSummary(0));
        var run = workspace.Run(new LoadTestContainer("podman", Image), "/usr/bin/podman", secrets: [new("APP_CLIENT_SECRET", "s3cr3t\nvalue")]);

        // Act
        var exception = await Record.ExceptionAsync(async () => await new K6LoadGenerator(runner).Run(run, TestContext.Current.CancellationToken));

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().Message
            .ShouldBe("The secret APP_CLIENT_SECRET contains a line break or a null character, which a container env file cannot carry.");
        runner.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("podman", new string[0])]
    [InlineData("docker", new[] { "--add-host", "host.docker.internal:host-gateway" })]
    public async Task Container_k6_mounts_the_scripts_read_only_and_never_pulls(string engine, string[] hostArguments)
    {
        // Arrange
        using var workspace = new K6RunWorkspace();
        var runner = ScriptedProcessRunner.AnswersInOrder(K6RunWorkspace.WritesSummary(0));
        var run = workspace.Run(new LoadTestContainer(engine, Image), "/usr/bin/" + engine);

        // Act
        var exitCode = await new K6LoadGenerator(runner).Run(run, TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(0);
        var arguments = runner.Runs.ShouldHaveSingleItem().StartInfo.ArgumentList.ToArray();
        arguments[4].ShouldMatch(@"\Asharedkernel-k6-[0-9a-f]{32}\z");
        var libraryMount = arguments.Where(static argument => argument.EndsWith(",target=/k6lib,readonly", StringComparison.Ordinal)).ShouldHaveSingleItem();
        arguments.ShouldBe(
        [
            "run",
            "--rm",
            "--pull=never",
            "--name",
            arguments[4],
            .. hostArguments,
            "--mount",
            "type=bind,source=" + run.ScriptDirectory + ",target=/k6,readonly",
            "--mount",
            "type=bind,source=" + run.RunDirectory + ",target=/results",
            "--mount",
            libraryMount,
            "-w",
            "/k6",
            Image,
            "run",
            "--no-usage-report",
            "--summary-export",
            "/results/k6-summary.json",
            "-e",
            "APP_BASE_URL=http://localhost:5000",
            "-e",
            "K6_NO_USAGE_REPORT=true",
            "--vus",
            "2",
            "/k6/scenarios/smoke.js",
        ]);
        runner.Runs[0].StartInfo.Environment.ContainsKey("GH_TOKEN").ShouldBeFalse();
        runner.Runs[0].StartInfo.Environment.ContainsKey("GITHUB_TOKEN").ShouldBeFalse();
        runner.Runs[0].StartInfo.Environment.ContainsKey("FORGEJO_TOKEN").ShouldBeFalse();
    }

    [Fact]
    public async Task A_container_run_mounts_the_helper_library_read_only()
    {
        // Arrange
        using var workspace = new K6RunWorkspace();
        var runner = ScriptedProcessRunner.AnswersInOrder(K6RunWorkspace.WritesSummary(0));
        var run = workspace.Run(new LoadTestContainer("podman", Image), "/usr/bin/podman");

        // Act
        _ = await new K6LoadGenerator(runner).Run(run, TestContext.Current.CancellationToken);

        // Assert
        var mount = runner.Runs.ShouldHaveSingleItem().StartInfo.ArgumentList
            .Where(static argument => argument.EndsWith(",target=/k6lib,readonly", StringComparison.Ordinal)).ShouldHaveSingleItem();
        var library = mount["type=bind,source=".Length..^",target=/k6lib,readonly".Length];
        File.Exists(Path.Combine(library, "auth.js")).ShouldBeTrue();
        File.Exists(Path.Combine(library, "summary.js")).ShouldBeTrue();
        var profiles = await File.ReadAllTextAsync(Path.Combine(library, "profiles.js"), TestContext.Current.CancellationToken);
        profiles.ShouldContain("export function selectProfile", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_container_run_that_exits_0_without_a_summary_fails()
    {
        // Arrange
        using var workspace = new K6RunWorkspace();
        var runner = ScriptedProcessRunner.AnswersInOrder(ProcessAnswers.Exit(0));

        // Act
        var exception = await Record.ExceptionAsync(async () => await new K6LoadGenerator(runner).Run(workspace.Run(new LoadTestContainer("podman", Image), "/usr/bin/podman"), TestContext.Current.CancellationToken));

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldBe(
            "k6 exited 0 but wrote no k6-summary.json in the results directory of the run. The container user must be able to write the results directory.");
    }

    [Fact]
    public async Task A_failed_container_run_returns_its_exit_code_without_a_summary()
    {
        // Arrange
        using var workspace = new K6RunWorkspace();
        var runner = ScriptedProcessRunner.AnswersInOrder(ProcessAnswers.Exit(7));

        // Act
        var exitCode = await new K6LoadGenerator(runner).Run(workspace.Run(new LoadTestContainer("podman", Image), "/usr/bin/podman"), TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(7);
    }

    [Fact]
    public async Task Cancellation_force_removes_the_container()
    {
        // Arrange
        using var workspace = new K6RunWorkspace();
        var runner = ScriptedProcessRunner.AnswersInOrder(
            ProcessAnswers.Throw(new OperationCanceledException()),
            ProcessAnswers.Exit(0));

        // Act
        var exception = await Record.ExceptionAsync(async () => await new K6LoadGenerator(runner).Run(workspace.Run(new LoadTestContainer("docker", Image), "/usr/bin/docker"), TestContext.Current.CancellationToken));

        // Assert
        exception.ShouldBeOfType<OperationCanceledException>();
        runner.Runs.Count.ShouldBe(2);
        var name = runner.Runs[0].StartInfo.ArgumentList[4];
        runner.Runs[1].StartInfo.FileName.ShouldBe("/usr/bin/docker");
        runner.Runs[1].StartInfo.ArgumentList.ShouldBe(["rm", "--force", name]);
        runner.Runs[1].StartInfo.RedirectStandardOutput.ShouldBeTrue();
        runner.Runs[1].StartInfo.RedirectStandardError.ShouldBeTrue();
        workspace.Error.ToString().ShouldBe(string.Empty);
    }

    [Fact]
    public async Task A_failed_removal_names_the_container_to_remove()
    {
        // Arrange
        using var workspace = new K6RunWorkspace();
        var runner = ScriptedProcessRunner.AnswersInOrder(
            ProcessAnswers.Throw(new OperationCanceledException()),
            ProcessAnswers.Throw(new Win32Exception("gone")));

        // Act
        await Record.ExceptionAsync(async () => await new K6LoadGenerator(runner).Run(workspace.Run(new LoadTestContainer("podman", Image), "/usr/bin/podman"), TestContext.Current.CancellationToken));

        // Assert
        var name = runner.Runs[0].StartInfo.ArgumentList[4];
        workspace.Error.ToString().ShouldBe($"Container {name} may still be running. Remove it with: podman rm --force {name}\n");
    }

    [Fact]
    public async Task A_k6_that_cannot_start_fails_with_the_operating_system_reason()
    {
        // Arrange
        using var workspace = new K6RunWorkspace();
        var missing = Path.Combine(workspace.Root, "missing", "k6");

        // Act
        var exception = await Record.ExceptionAsync(async () => await new K6LoadGenerator(new SystemProcessRunner()).Run(workspace.Run(executable: missing), TestContext.Current.CancellationToken));

        // Assert
        var failure = exception.ShouldBeOfType<InvalidOperationException>();
        failure.Message.ShouldStartWith("Failed to start " + missing + ": ", StringComparison.Ordinal);
        failure.InnerException.ShouldBeOfType<Win32Exception>();
    }

    [Fact]
    public void Validation_applies_the_settings_permissions()
    {
        // Arrange
        using var workspace = new K6RunWorkspace();
        var generator = new K6LoadGenerator(ScriptedProcessRunner.AnswersInOrder());
        var settings = new LoadTestSettings { Root = workspace.Root, ConfigurationPath = ".config/sharedkernel-k6.json", Scenario = "smoke", AllowHttpDebug = true };

        // Act
        var allowed = Record.Exception(() => generator.ValidateArguments(["--http-debug"], [], settings));
        var rejected = Record.Exception(() => generator.ValidateArguments(["--out", "json=x.json"], [], settings));

        // Assert
        allowed.ShouldBeNull();
        rejected.ShouldBeOfType<InvalidOperationException>();
        generator.Command.ShouldBe("k6");
        generator.ControlledVariables.ShouldBe([new("K6_NO_USAGE_REPORT", "true")]);
    }
}
