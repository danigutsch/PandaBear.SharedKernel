using System.Diagnostics;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Tests the real process runner with small Unix tools.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class SystemToolRunnerTests
{
    [UnixToolsFact]
    public async Task Standard_input_reaches_the_process_and_its_output_comes_back_as_bytes()
    {
        // Arrange
        var input = Encoding.UTF8.GetBytes("secret-on-stdin");

        // Act
        using var result = await new SystemToolRunner().Run(new ToolRequest(UnixTools.Cat, [], standardInput: input), TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0);
        result.StandardOutput.RevealUtf8().ShouldBe("secret-on-stdin");
        result.StandardError.ShouldBe(string.Empty);
    }

    [UnixToolsFact]
    public async Task Large_input_and_output_do_not_deadlock()
    {
        // Arrange
        var input = new byte[3 * 1024 * 1024];
        Array.Fill(input, (byte)'x');

        // Act
        using var result = await new SystemToolRunner().Run(new ToolRequest(UnixTools.Cat, [], standardInput: input), TestContext.Current.CancellationToken);

        // Assert
        result.StandardOutput.Length.ShouldBe(input.Length);
    }

    [UnixToolsFact]
    public async Task The_child_inherits_no_environment_except_the_request_and_the_c_locale()
    {
        // Arrange
        var request = new ToolRequest(UnixTools.Env, [], new Dictionary<string, string> { ["ONLY_THIS"] = "value" });

        // Act
        using var result = await new SystemToolRunner().Run(request, TestContext.Current.CancellationToken);

        // Assert
        result.StandardOutput.RevealUtf8().Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToArray().ShouldBe(["LC_ALL=C", "ONLY_THIS=value"]);
    }

    [UnixToolsFact]
    public async Task A_forge_token_in_the_request_never_reaches_the_child()
    {
        // Arrange
        var request = new ToolRequest(UnixTools.Env, [], new Dictionary<string, string> { ["GH_TOKEN"] = "token", ["forgejo_token"] = "token", ["KEPT"] = "value" });

        // Act
        using var result = await new SystemToolRunner().Run(request, TestContext.Current.CancellationToken);

        // Assert
        result.StandardOutput.RevealUtf8().Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToArray().ShouldBe(["KEPT=value", "LC_ALL=C"]);
    }

    [UnixToolsFact]
    public async Task An_attached_child_returns_its_exit_code()
    {
        // Act
        var exitCode = await new SystemToolRunner().RunAttached(new ToolRequest(UnixTools.Shell, ["-c", "exit 3"]), TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(3);
    }

    [UnixToolsFact]
    public async Task An_attached_child_gets_only_the_request_environment_without_forge_tokens_or_a_forced_locale()
    {
        // Arrange
        var request = new ToolRequest(
            UnixTools.Shell,
            ["-c", "[ \"$KEPT\" = value ] && [ -z \"$GH_TOKEN\" ] && [ -z \"$LC_ALL\" ] && [ -z \"$USER\" ]"],
            new Dictionary<string, string> { ["KEPT"] = "value", ["GH_TOKEN"] = "token" });

        // Act
        var exitCode = await new SystemToolRunner().RunAttached(request, TestContext.Current.CancellationToken);

        // Assert
        exitCode.ShouldBe(0);
    }

    [LinuxFact]
    public async Task A_canceled_attached_child_cleans_up_and_returns_its_exit_code()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        using var cancellation = new CancellationTokenSource();
        var script = $"trap 'echo done > {directory.Path}/cleaned; exit 42' TERM; echo ready > {directory.Path}/ready; while :; do sleep 0.05; done";
        var run = new SystemToolRunner().RunAttached(AttachedShell.Request(script), cancellation.Token);
        await AttachedShell.WaitForFile(Path.Combine(directory.Path, "ready"));

        // Act
        await cancellation.CancelAsync();
        var exitCode = await run;

        // Assert
        exitCode.ShouldBe(42);
        Path.Combine(directory.Path, "cleaned").ShouldExistAsFile();
    }

    [LinuxFact]
    public async Task A_canceled_attached_child_that_does_not_end_is_killed_after_the_grace_period()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        using var cancellation = new CancellationTokenSource();
        var ready = Path.Combine(directory.Path, "ready");
        var run = new SystemToolRunner(TimeSpan.FromMinutes(1), TimeSpan.FromMilliseconds(300))
            .RunAttached(AttachedShell.Request($"trap '' TERM; echo ready > {ready}; while :; do sleep 0.05; done"), cancellation.Token);
        await AttachedShell.WaitForFile(ready);

        // Act
        await cancellation.CancelAsync();
        Func<Task> act = async () => _ = await run;

        // Assert
        await act.ShouldThrowAssignableTo<OperationCanceledException>();
    }

    [LinuxFact]
    public async Task A_canceled_attached_child_without_a_graceful_end_is_killed_at_once()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        using var cancellation = new CancellationTokenSource();
        var ready = Path.Combine(directory.Path, "ready");
        var cleaned = Path.Combine(directory.Path, "cleaned");
        var request = AttachedShell.Request($"trap 'echo done > {cleaned}; exit 42' TERM; echo ready > {ready}; while :; do sleep 0.05; done", endsGracefully: false);
        var run = new SystemToolRunner().RunAttached(request, cancellation.Token);
        await AttachedShell.WaitForFile(ready);

        // Act
        await cancellation.CancelAsync();
        Func<Task> act = async () => _ = await run;

        // Assert
        await act.ShouldThrowAssignableTo<OperationCanceledException>();
        cleaned.ShouldNotExistAsFile();
    }

    [Fact]
    public async Task An_attached_request_with_standard_input_is_refused()
    {
        // Arrange
        var request = new ToolRequest(Environment.ProcessPath!, [], standardInput: "data"u8.ToArray());

        // Act
        var run = async () => await new SystemToolRunner().RunAttached(request, TestContext.Current.CancellationToken);

        // Assert
        await run.ShouldThrow<ArgumentException>();
    }

    [UnixToolsFact]
    public async Task The_child_starts_in_the_requested_working_directory()
    {
        // Arrange
        using var directory = new TemporaryDirectory();

        // Act
        using var result = await new SystemToolRunner().Run(new ToolRequest(UnixTools.Shell, ["-c", "pwd -P"], workingDirectory: directory.Path), TestContext.Current.CancellationToken);

        // Assert
        result.StandardOutput.RevealUtf8().Trim().ShouldBe(Path.GetFullPath(directory.Path).TrimEnd('/'));
    }

    [Fact]
    public void A_relative_working_directory_is_refused()
    {
        // Act
        Action act = () => _ = new ToolRequest("/usr/bin/age", [], workingDirectory: "relative");

        // Assert
        act.ShouldThrow<ArgumentException>();
    }

    [UnixToolsFact]
    public async Task The_exit_code_and_error_text_are_returned()
    {
        // Act
        using var result = await new SystemToolRunner().Run(new ToolRequest(UnixTools.Shell, ["-c", "echo out; echo warn >&2; exit 3"]), TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(3);
        result.StandardOutput.RevealUtf8().ShouldBe("out\n");
        result.StandardError.ShouldBe("warn\n");
    }

    [UnixToolsFact]
    public async Task A_process_that_ignores_its_input_and_exits_is_not_an_error()
    {
        // Arrange
        var input = new byte[4 * 1024 * 1024];

        // Act
        using var result = await new SystemToolRunner().Run(new ToolRequest(UnixTools.Shell, ["-c", "exit 0"], standardInput: input), TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(0);
    }

    [UnixToolsFact]
    public async Task Endless_output_ends_the_process_with_an_output_limit_error()
    {
        // Arrange
        var stopwatch = Stopwatch.StartNew();

        // Act
        Func<Task> act = async () => await new SystemToolRunner().Run(new ToolRequest(UnixTools.Yes, []), TestContext.Current.CancellationToken);

        // Assert
        var exception = await act.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain("more output than the limit", StringComparison.Ordinal);
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(60));
    }

    [UnixToolsFact]
    public async Task Endless_error_output_is_limited_too()
    {
        // Act
        Func<Task> act = async () => await new SystemToolRunner().Run(new ToolRequest(UnixTools.Shell, ["-c", "yes >&2"]), TestContext.Current.CancellationToken);

        // Assert
        await act.ShouldThrow<InvalidOperationException>();
    }

    [UnixToolsFact]
    public async Task A_process_that_runs_too_long_is_stopped_with_a_timeout()
    {
        // Act
        Func<Task> act = async () => await new SystemToolRunner(TimeSpan.FromMilliseconds(300)).Run(new ToolRequest(UnixTools.Shell, ["-c", "sleep 30"]), TestContext.Current.CancellationToken);

        // Assert
        await act.ShouldThrow<TimeoutException>();
    }

    [UnixToolsFact]
    public async Task Cancellation_stops_the_process_and_throws()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        // Act
        Func<Task> act = async () => await new SystemToolRunner().Run(new ToolRequest(UnixTools.Shell, ["-c", "sleep 30"]), cancellation.Token);

        // Assert
        await act.ShouldThrowAssignableTo<OperationCanceledException>();
    }

    [UnixToolsFact]
    public async Task A_program_that_does_not_exist_is_a_start_failure()
    {
        // Act
        Func<Task> act = async () => await new SystemToolRunner().Run(new ToolRequest("/nonexistent/program", []), TestContext.Current.CancellationToken);

        // Assert
        await act.ShouldThrow<ProcessStartException>();
    }

    [Fact]
    public async Task The_time_limit_must_be_positive_and_the_request_is_required()
    {
        // Act
        Action zero = () => _ = new SystemToolRunner(TimeSpan.Zero);
        Func<Task> noRequest = async () => await new SystemToolRunner().Run(null!, TestContext.Current.CancellationToken);

        // Assert
        zero.ShouldThrow<ArgumentOutOfRangeException>();
        await noRequest.ShouldThrow<ArgumentNullException>();
    }
}
