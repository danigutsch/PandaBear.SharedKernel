using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using SharedKernel.Processes;

namespace SharedKernel.Repositories;

/// <summary>Runs Gitleaks over the repository and moves its validated SARIF report to the destination.</summary>
public static class SecurityScanner
{
    /// <summary>Runs Gitleaks resolved from PATH with the real process runner.</summary>
    public static async Task<int> Run(string root, string destination, TextWriter output, TextWriter error, CancellationToken cancellationToken) =>
        await Run(root, destination, output, error,
            PathExecutableResolver.Default.Find("gitleaks"),
            RunProcess, cancellationToken).ConfigureAwait(false);

    /// <summary>Runs the scan with an injected executable and process runner, validates the SARIF report, and returns 0 for no findings, 1 for findings, 3 for scanner failure.</summary>
    /// <param name="root">The repository root that Gitleaks scans.</param>
    /// <param name="destination">The report directory; an existing report is preserved.</param>
    /// <param name="output">The writer that receives the scan summary.</param>
    /// <param name="error">The writer that receives failures.</param>
    /// <param name="executable">The absolute Gitleaks path, or <see langword="null"/> when Gitleaks is not installed.</param>
    /// <param name="runProcess">Runs Gitleaks and returns its exit code.</param>
    /// <param name="cancellationToken">The token that cancels the scan.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="output"/>, <paramref name="error"/>, or <paramref name="runProcess"/> is <see langword="null"/>.</exception>
    public static async Task<int> Run(
        string root, string destination, TextWriter output, TextWriter error, string? executable,
        Func<ProcessStartInfo, CancellationToken, Task<int>> runProcess, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(runProcess);

        if (executable is null)
        {
            await error.WriteLineAsync("security: Gitleaks is not installed.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return 3;
        }

        var temporary = Directory.CreateTempSubdirectory("sharedkernel-security-");
        try
        {
            for (var directory = new DirectoryInfo(destination); directory is not null; directory = directory.Parent)
            {
                if (directory.LinkTarget is not null)
                {
                    throw new InvalidOperationException("Symbolic links are not supported in report paths.");
                }
            }

            var report = Path.Combine(temporary.FullName, "gitleaks.sarif");
            var startInfo = new ProcessStartInfo(executable)
            {
                WorkingDirectory = root,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var argument in new[] { "dir", ".", "--redact=100", "--no-banner", "--exit-code", "10", "--report-format", "sarif", "--report-path", report })
            {
                startInfo.ArgumentList.Add(argument);
            }

            startInfo.Environment.Remove("GITLEAKS_CONFIG");
            startInfo.Environment.Remove("GITLEAKS_CONFIG_TOML");
            var exitCode = await runProcess(startInfo, cancellationToken).ConfigureAwait(false);
            if (exitCode is not (0 or 10))
            {
                await error.WriteLineAsync($"security: Gitleaks failed with exit code {exitCode.ToString(CultureInfo.InvariantCulture)}.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
                return 3;
            }

            var findings = await CountFindings(report, cancellationToken).ConfigureAwait(false);
            if ((exitCode == 0) != (findings == 0))
            {
                throw new InvalidOperationException("Inconsistent scanner result.");
            }

            Directory.CreateDirectory(destination);
            File.Move(report, Path.Combine(destination, "gitleaks.sarif"), overwrite: false);
            await output.WriteLineAsync($"Security scan completed: {findings.ToString(CultureInfo.InvariantCulture)} finding(s).".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return findings == 0 ? 0 : 1;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await error.WriteLineAsync("security: Gitleaks was canceled.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return 3;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException
            or JsonException or KeyNotFoundException or Win32Exception or TimeoutException or NotSupportedException)
        {
            await error.WriteLineAsync("security: Gitleaks execution or report validation failed.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return 3;
        }
        finally
        {
            temporary.Delete(recursive: true);
        }
    }

    /// <summary>Runs a scanner, discards what it writes, and stops it after ten minutes.</summary>
    /// <exception cref="InvalidOperationException">The scanner cannot start.</exception>
    /// <exception cref="TimeoutException">The scanner ran longer than ten minutes.</exception>
    internal static async Task<int> RunProcess(ProcessStartInfo startInfo, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start Gitleaks.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        try
        {
            var stdout = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null, timeout.Token);
            var stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null, timeout.Token);
            await Task.WhenAll(process.WaitForExitAsync(timeout.Token), stdout, stderr).ConfigureAwait(false);
            return process.ExitCode;
        }
        catch (OperationCanceledException exception)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                using var cleanupTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await process.WaitForExitAsync(cleanupTimeout.Token).ConfigureAwait(false);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new TimeoutException("Gitleaks timed out.", exception);
        }
    }

    /// <summary>Reads the report of the scanner and counts its findings.</summary>
    private static async Task<int> CountFindings(string report, CancellationToken cancellationToken)
    {
        if (!File.Exists(report) || new FileInfo(report).Length > SarifReport.DefaultMaxBytes)
        {
            throw new InvalidOperationException("Missing or oversized scanner report.");
        }

        var reading = File.OpenRead(report);
        await using (reading.ConfigureAwait(false))
        {
            var sarif = await SarifReport.Read(reading, SarifReport.DefaultMaxBytes, cancellationToken).ConfigureAwait(false);
            return sarif.Runs == 0 ? throw new InvalidOperationException("Invalid scanner report.") : sarif.Results.Count;
        }
    }
}
