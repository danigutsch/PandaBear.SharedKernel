using System.ComponentModel;
using System.Diagnostics;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Testing;

/// <summary>Runs external processes for tests.</summary>
public static class TestProcess
{
    /// <summary>
    /// Runs a process to completion, capturing standard output and standard error, and kills its process tree when
    /// <paramref name="ct" /> is canceled. A <c>dotnet</c> run gets the variables of
    /// <see cref="ProcessEnvironment.DisableBuildServers"/>, which <paramref name="environment"/> can replace.
    /// </summary>
    /// <param name="fileName">The executable to start.</param>
    /// <param name="workingDirectory">The working directory of the process.</param>
    /// <param name="arguments">The arguments passed without shell interpretation.</param>
    /// <param name="ct">Cancels the wait and kills the process.</param>
    /// <param name="environment">Environment variables to set or, with a <see langword="null" /> value, to remove.</param>
    /// <returns>The exit code and captured output.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="arguments"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the process does not start.</exception>
    public static async Task<TestProcessResult> Run(
        string fileName,
        string workingDirectory,
        IReadOnlyList<string> arguments,
        CancellationToken ct,
        IReadOnlyDictionary<string, string?>? environment = null)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var startInfo = new ProcessStartInfo(fileName, arguments)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        if (DotnetStartInfo.IsDotnet(fileName))
        {
            ProcessEnvironment.DisableBuildServers(startInfo);
        }

        if (environment is not null)
        {
            foreach (var variable in environment)
            {
                startInfo.Environment[variable.Key] = variable.Value;
            }
        }

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"Process '{fileName}' did not start.");
        var standardOutput = BoundedReader.ReadAllText(process.StandardOutput, BoundedReader.ReportFileLimit, CancellationToken.None);
        var standardError = BoundedReader.ReadAllText(process.StandardError, BoundedReader.ReportFileLimit, CancellationToken.None);
        try
        {
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    using var terminationTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    await process.WaitForExitAsync(terminationTimeout.Token).ConfigureAwait(false);
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException
                or Win32Exception
                or NotSupportedException
                or OperationCanceledException)
            {
                // Preserve the original cancellation after best-effort child cleanup.
            }

            var outputDrain = Task.WhenAll(standardOutput, standardError);
            try
            {
                await outputDrain.WaitAsync(TimeSpan.FromSeconds(2), CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is TimeoutException
                or IOException
                or InvalidOperationException)
            {
                _ = outputDrain.ContinueWith(
                    static completed => _ = completed.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }

            throw;
        }

        return new TestProcessResult(
            process.ExitCode,
            await standardOutput.ConfigureAwait(false),
            await standardError.ConfigureAwait(false));
    }
}
