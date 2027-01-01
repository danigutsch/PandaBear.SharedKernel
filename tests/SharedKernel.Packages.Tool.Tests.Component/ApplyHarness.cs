using System.CommandLine;
using SharedKernel.Packages.Review;

namespace SharedKernel.Packages.Tool.Tests.Component;

/// <summary>Runs <c>apply</c> with a scripted observer and a scripted installer.</summary>
internal static class ApplyHarness
{
    /// <summary>Creates an observer whose package tools list nothing.</summary>
    public static ScriptedProcessRunner NothingInstalled() => ScriptedProcessRunner.Answering(static _ => new ProcessOutput(0, ""));

    /// <summary>Creates an observer of a host that has apt and npm without packages, mise without tools, and no snap program.</summary>
    public static ScriptedProcessRunner FreshHost() => ScriptedProcessRunner.Answering(static run => Path.GetFileName(run.FileName) switch
    {
        "stat" => new ProcessOutput(1, "", "No such file or directory"),
        "mise" or "npm" => new ProcessOutput(0, "{}"),
        _ => new ProcessOutput(0, ""),
    });

    /// <summary>Returns a <c>snap list</c> table that holds the <c>example</c> snap when <paramref name="installed"/>.</summary>
    public static string Snaps(bool installed) =>
        "Name Version Rev Tracking Publisher Notes\n" + (installed ? "example 1.0 1 latest/stable synthetic -\n" : "");

    /// <summary>Runs <c>apply</c> against <paramref name="root"/> with every package tool present.</summary>
    public static async Task<(int ExitCode, string Output, string Error)> Run(
        string root, IProcessRunner observer, IProcessRunner installer, params string[] arguments) =>
        await Run(root, observer, installer, PackagesToolHarness.ResolveAll, arguments).ConfigureAwait(false);

    /// <summary>Runs <c>apply</c> against <paramref name="root"/> and returns the exit code, output, and error.</summary>
    public static async Task<(int ExitCode, string Output, string Error)> Run(
        string root, IProcessRunner observer, IProcessRunner installer, Func<string, string?> resolve, params string[] arguments) =>
        await Run(root, new PackageHost(new ExecutableMap(resolve), observer, installer, root), arguments).ConfigureAwait(false);

    /// <summary>Runs <c>apply</c> on <paramref name="host"/> against <paramref name="root"/> and returns the exit code, output, and error.</summary>
    public static async Task<(int ExitCode, string Output, string Error)> Run(string root, PackageHost host, params string[] arguments)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exitCode = await PackagesCommandLine
            .Create(root, host, UpdateSources.CreateDefault, PackageReviewTerminal.Console)
            .Parse(["apply", "--root", root, .. arguments])
            .InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        return (exitCode, output.ToString(), error.ToString());
    }
}
