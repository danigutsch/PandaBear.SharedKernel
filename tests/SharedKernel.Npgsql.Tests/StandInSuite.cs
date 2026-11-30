using System.Diagnostics;
using SharedKernel.TestServices.Host;

namespace SharedKernel.Npgsql.Tests;

/// <summary>
/// Stands in for the <c>dotnet test</c> process and the started services of <see cref="DotnetTest.RunWithServices"/>: a POSIX shell
/// command instead of a suite, and services that start no container and count their stops.
/// </summary>
internal static class StandInSuite
{
    /// <summary>Explains the skip on a platform without a POSIX shell.</summary>
    public const string UnavailableReason = "The stand-in suite is a POSIX shell command.";

    /// <summary>Gets a value indicating whether the platform has no POSIX shell, for xUnit <c>SkipWhen</c> conditions.</summary>
    public static bool IsUnavailable => OperatingSystem.IsWindows();

    /// <summary>Returns services that hand over one PostgreSQL value, name two containers, and call <paramref name="stop"/> when disposed.</summary>
    public static StartedTestServices Services(Action stop) =>
        new(
            [(SharedTestServices.Variables[0], "postgres value")],
            () =>
            {
                stop();
                return ValueTask.CompletedTask;
            })
        {
            Containers = ["postgres", "umami"],
        };

    /// <summary>Starts <c>/bin/sh -c</c> with <paramref name="command"/> in place of the suite.</summary>
    public static Process Shell(string command) =>
        Process.Start(new ProcessStartInfo("/bin/sh") { ArgumentList = { "-c", command }, UseShellExecute = false })
            ?? throw new InvalidOperationException("The stand-in suite did not start.");

    /// <summary>Reports whether the process with <paramref name="processId"/> is still running.</summary>
    public static bool IsRunning(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
