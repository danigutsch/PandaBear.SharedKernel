using System.CommandLine;
using SharedKernel.Packages.Review;

namespace SharedKernel.Packages.Tool.Tests.Component;

/// <summary>Runs the tool in a temporary repository with fake package tools.</summary>
internal static class PackagesToolHarness
{
    /// <summary>Resolves no tool at all.</summary>
    public static string? ResolveNone(string command) => null;

    /// <summary>Resolves every known tool to a fake absolute path.</summary>
    public static string? ResolveAll(string command) => "/fake/" + command;

    /// <summary>Resolves every known tool except cargo.</summary>
    public static string? ResolveWithoutCargo(string command) => command == "cargo" ? null : "/fake/" + command;

    /// <summary>Writes <paramref name="configuration"/> as the repository's configuration file and returns the directory.</summary>
    public static TemporaryDirectory CreateRepository(string? configuration)
    {
        var directory = new TemporaryDirectory();
        if (configuration is not null)
        {
            Directory.CreateDirectory(Path.Combine(directory.Path, ".config"));
            var file = Path.Combine(directory.Path, ".config", "sharedkernel-packages.json");
            File.WriteAllText(file, configuration);
            if (!OperatingSystem.IsWindows())
            {
                // WHY: With a umask of 002 the group could write to both, which the tool refuses.
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                File.SetUnixFileMode(Path.Combine(directory.Path, ".config"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        return directory;
    }

    /// <summary>Runs the command line against <paramref name="root"/> and returns the exit code, output, and error.</summary>
    public static async Task<(int ExitCode, string Output, string Error)> Run(
        string root,
        IProcessRunner runner,
        Func<string, string?> resolve,
        params string[] arguments)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exitCode = await PackagesCommandLine
            .Create(root, new ExecutableMap(resolve), runner)
            .Parse(["plan", "--root", root, .. arguments])
            .InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        return (exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Runs the command line with exactly <paramref name="arguments"/> on <paramref name="host"/>, without a terminal.</summary>
    public static async Task<(int ExitCode, string Output, string Error)> RunOn(string root, PackageHost host, params string[] arguments) =>
        await RunUntil(root, host, arguments, TestContext.Current.CancellationToken);

    /// <summary>Runs the command line like <see cref="RunOn"/> until <paramref name="cancellation"/> is canceled.</summary>
    public static async Task<(int ExitCode, string Output, string Error)> RunUntil(
        CancellationTokenSource cancellation, string root, PackageHost host, params string[] arguments) =>
        await RunUntil(root, host, arguments, cancellation.Token);

    private static async Task<(int ExitCode, string Output, string Error)> RunUntil(
        string root, PackageHost host, string[] arguments, CancellationToken ct)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var terminal = new PackageReviewTerminal(static () => false, static (_, _) => throw new InvalidOperationException("The output is redirected."));
        var exitCode = await PackagesCommandLine
            .Create(root, host, ReviewToolHarness.RefuseNetwork, terminal)
            .Parse(arguments)
            .InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, ct);
        return (exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Runs the command line with exactly <paramref name="arguments"/>, resolving a relative <c>--root</c> and the default root from <paramref name="workingDirectory"/>.</summary>
    public static async Task<(int ExitCode, string Output, string Error)> RunWithArguments(
        string workingDirectory,
        IProcessRunner runner,
        Func<string, string?> resolve,
        params string[] arguments)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exitCode = await PackagesCommandLine
            .Create(workingDirectory, new ExecutableMap(resolve), runner)
            .Parse(arguments)
            .InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        return (exitCode, output.ToString(), error.ToString());
    }
}
