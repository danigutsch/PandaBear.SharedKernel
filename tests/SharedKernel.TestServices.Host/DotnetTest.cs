using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.TestServices.Host;

/// <summary>Runs the prebuilt test suite with the services owned by this host.</summary>
internal static class DotnetTest
{
    /// <summary>Waits for the test process and stops its descendants if the host receives a cancellation request.</summary>
    /// <param name="arguments">The arguments following the test verb.</param>
    /// <param name="values">Service variables supplied to the child.</param>
    /// <param name="ct">Cancels the test run.</param>
    /// <returns>The exit code from dotnet test.</returns>
    internal static async Task<int> Run(
        IEnumerable<string> arguments,
        IReadOnlyList<(string Variable, string Value)> values,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var process = ProcessTree.Start(CreateStartInfo(arguments, values));
        try
        {
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
            return process.ExitCode;
        }
        finally
        {
            await ProcessTree.Terminate(process, TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        }
    }

    /// <summary>Prepares an invocation that inherits the working directory and streams of the host.</summary>
    /// <param name="arguments">The arguments following the test verb.</param>
    /// <param name="values">Service variables supplied to the child.</param>
    /// <returns>The test command with each service value in its environment.</returns>
    internal static ProcessStartInfo CreateStartInfo(IEnumerable<string> arguments, IReadOnlyList<(string Variable, string Value)> values)
    {
        var startInfo = new ProcessStartInfo(PathExecutableResolver.Default.Resolve("dotnet")) { UseShellExecute = false };
        ProcessEnvironment.RemoveForgeTokens(startInfo);
        startInfo.ArgumentList.Add("test");
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (var (variable, value) in values)
        {
            startInfo.Environment[variable] = value;
        }

        return startInfo;
    }
}
