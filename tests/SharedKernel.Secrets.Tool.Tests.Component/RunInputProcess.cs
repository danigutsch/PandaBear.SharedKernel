using System.Diagnostics;
using System.Globalization;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Starts and signals the actual executable with <c>run --value-stdin</c>.</summary>
internal static class RunInputProcess
{
    /// <summary>Gets the path of the executable.</summary>
    public static string Tool => Path.Combine(AppContext.BaseDirectory, "SharedKernel.Secrets.Tool");

    /// <summary>Returns the arguments that start a program with one variable.</summary>
    public static string[] Words(string client) => ["run", "--value-stdin", "--variable", "CLIENT_KEY", "--", client];

    /// <summary>Starts the executable with a pipe as standard input.</summary>
    public static Process Start(SecretsToolScenario repository, string client) =>
        Process.Start(new ProcessStartInfo(Tool, Words(client)) { WorkingDirectory = repository.Root, RedirectStandardInput = true }).ShouldNotBeNull();

    /// <summary>Sends SIGTERM and waits for the end.</summary>
    public static async Task Terminate(Process tool)
    {
        using var kill = Process.Start("/bin/kill", ["-s", "TERM", tool.Id.ToString(CultureInfo.InvariantCulture)]);
        await kill.WaitForExitAsync(TestContext.Current.CancellationToken);
        await tool.WaitForExitAsync(TestContext.Current.CancellationToken);
    }
}
