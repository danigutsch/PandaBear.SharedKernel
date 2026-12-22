using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using SharedKernel.Processes;

namespace SharedKernel.Testing.CodeFixRunner.Tests.Component;

/// <summary>
/// Runs the built code-fix runner with <c>dotnet exec</c> in its own process, which has its own working directory and
/// MSBuild registration.
/// </summary>
internal static class CodeFixRunnerProcess
{
    // A run that adds a helper file starts the runner, the workspace build host and six SDK evaluations one after another:
    // about five processor seconds, three seconds of wall time on an idle machine. Its wall time is that work divided by
    // the processor share its process tree gets: 19 seconds at a quarter of one processor and 60 seconds at a tenth, which
    // a full-solution run with every test module in parallel reaches. Five minutes still ends a child that stopped making
    // progress while it leaves a working one a fiftieth of a processor.
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromMinutes(5);

    /// <summary>Runs the tool and waits at most five minutes for it to exit.</summary>
    /// <exception cref="TimeoutException">The tool ran longer; its process tree was ended.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled; the process tree was ended.</exception>
    public static async Task<CodeFixRunnerInvocationResult> Run(string workingDirectory, IReadOnlyList<string> args, CancellationToken ct) =>
        await Run(workingDirectory, args, ExitTimeout, ct);

    /// <summary>Runs the tool and waits at most <paramref name="exitTimeout"/> for it to exit.</summary>
    /// <exception cref="TimeoutException">The tool ran longer; its process tree was ended.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled; the process tree was ended.</exception>
    public static async Task<CodeFixRunnerInvocationResult> Run(string workingDirectory, IReadOnlyList<string> args, TimeSpan exitTimeout, CancellationToken ct) =>
        await RunProcess(RunnerStartInfo(workingDirectory, args), exitTimeout, ct);

    /// <summary>Counts the helper in the target SDK's evaluated compile items for one configuration.</summary>
    public static async Task<int> CountHelperCompileItems(string projectPath, string configuration, CancellationToken ct)
    {
        var result = await RunProcess(CompileItemsStartInfo(projectPath, configuration), ExitTimeout, ct);
        result.ExitCode.ShouldBe(0, result.Error);
        using var json = JsonDocument.Parse(result.Output);
        return json.RootElement.GetProperty("Items").GetProperty("Compile").EnumerateArray()
            .Count(item => item.GetProperty("Filename").GetString() == "SampleTestsHelpers");
    }

    /// <summary>Describes the <c>dotnet exec</c> child that runs the built tool.</summary>
    public static ProcessStartInfo RunnerStartInfo(string workingDirectory, IReadOnlyList<string> args)
    {
        var startInfo = Dotnet(workingDirectory);
        startInfo.Environment["DOTNET_CLI_CONTEXT_VERBOSE"] = "true";
        startInfo.ArgumentList.Add("exec");
        startInfo.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "SharedKernel.Testing.CodeFixRunner.dll"));
        foreach (var arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }

        return startInfo;
    }

    /// <summary>Describes the SDK evaluation that lists the compile items of one configuration as JSON.</summary>
    public static ProcessStartInfo CompileItemsStartInfo(string projectPath, string configuration)
    {
        var startInfo = Dotnet(Path.GetDirectoryName(projectPath)!);
        // WHY: Keep the independent compile-membership assertion on the SDK's JSON output.
        startInfo.Environment["DOTNET_CLI_CONTEXT_VERBOSE"] = "false";
        startInfo.Environment["DOTNET_NOLOGO"] = "true";
        startInfo.ArgumentList.Add("msbuild");
        startInfo.ArgumentList.Add(projectPath);
        startInfo.ArgumentList.Add("-nologo");
        startInfo.ArgumentList.Add("-nodeReuse:false");
        startInfo.ArgumentList.Add("-getItem:Compile");
        startInfo.ArgumentList.Add("-p:Configuration=" + configuration);
        return startInfo;
    }

    // The SDK otherwise sends an evaluation to the MSBuild server that every build of the user shares. That server outlives
    // the test, is outside the process tree a time limit ends, and costs a second of waiting whenever another build holds it.
    private static ProcessStartInfo Dotnet(string workingDirectory)
    {
        var startInfo = new ProcessStartInfo(PathExecutableResolver.Default.Resolve("dotnet")) { WorkingDirectory = workingDirectory };
        ProcessEnvironment.DisableBuildServers(startInfo);
        return startInfo;
    }

    private static async Task<CodeFixRunnerInvocationResult> RunProcess(ProcessStartInfo startInfo, TimeSpan exitTimeout, CancellationToken ct)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            // WHY: The runner ends the process tree on a timeout, on cancellation and on output above its limit.
            var result = await new BoundedProcessRunner(exitTimeout).Run(startInfo, forward: null, ct);
            return new CodeFixRunnerInvocationResult(result.ExitCode, result.StandardOutput, result.StandardError);
        }
        catch (TimeoutException exception)
        {
            throw new TimeoutException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{exception.Message} Ended after {Stopwatch.GetElapsedTime(started).TotalSeconds:F1} seconds in {startInfo.WorkingDirectory}: {startInfo.FileName} {string.Join(' ', startInfo.ArgumentList)}"),
                exception);
        }
    }
}
