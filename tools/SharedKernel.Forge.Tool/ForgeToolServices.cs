using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using SharedKernel.Processes;

namespace SharedKernel.Forge.Tool;

/// <summary>What the commands take from the machine, so that tests can replace it.</summary>
/// <param name="CreateHandler">Creates the HTTP handler of one command, which disposes it.</param>
/// <param name="GetEnvironmentVariable">Reads an environment variable, such as <c>FORGEJO_TOKEN</c>, or returns <see langword="null"/>.</param>
/// <param name="Time">Tells the time of each reported line.</param>
/// <param name="StartDetached">Starts this tool again with the given arguments in a session of its own, in the given directory, and returns its process id.</param>
internal sealed record ForgeToolServices(
    Func<HttpMessageHandler> CreateHandler,
    Func<string, string?> GetEnvironmentVariable,
    TimeProvider Time,
    Func<IReadOnlyList<string>, string, int> StartDetached)
{
    /// <summary>Gets the user agent of every request: <c>sharedkernel-forge/&lt;version&gt;</c>.</summary>
    public static ProductInfoHeaderValue UserAgent { get; } = new(
        "sharedkernel-forge",
        typeof(ForgeToolServices).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0");

    /// <summary>Creates the services of the real tool: HTTPS without cookies or automatic redirects, so the token never reaches another address, the process environment, and the system clock.</summary>
    public static ForgeToolServices CreateDefault() => new(
        static () => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false },
        Environment.GetEnvironmentVariable,
        TimeProvider.System,
        StartSelf);

    // A train is a foreground process, so one started from a shell that returns would end with it. setsid gives it a session of its own.
    private static int StartSelf(IReadOnlyList<string> arguments, string workingDirectory)
    {
        var setsid = PathExecutableResolver.Default.Find("setsid")
            ?? throw new InvalidOperationException("--detach needs the setsid program, which was not found in an absolute PATH directory. Run the train in the foreground, or under a service manager.");
        var self = Environment.ProcessPath ?? throw new InvalidOperationException("The path of this program is not known, so it cannot be started again.");
        var start = new ProcessStartInfo(setsid) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = workingDirectory };
        start.ArgumentList.Add("--fork");
        start.ArgumentList.Add(self);

        // WHY: a tool that the dotnet host runs is started again through the host, with its own assembly as the first argument.
        if (Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            start.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
        }

        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("setsid could not be started.");
        process.WaitForExit();
        return process.ExitCode == 0 ? process.Id : throw new InvalidOperationException("setsid could not start the train.");
    }
}
