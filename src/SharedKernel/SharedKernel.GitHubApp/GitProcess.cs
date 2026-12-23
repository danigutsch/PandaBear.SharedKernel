using System.Diagnostics;
using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.GitHubApp;

/// <summary>Runs <c>git</c> without a prompt, a shell, or the host's credentials, and returns its exact output bytes.</summary>
internal static class GitProcess
{
    /// <summary>Runs <c>git</c> in <paramref name="directory"/> and returns what it wrote to standard output.</summary>
    /// <exception cref="GitHubAppException"><c>git</c> cannot be started or exits with a failure; the message carries its standard error.</exception>
    internal static async Task<byte[]> Run(string directory, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        using var process = Start(GitStartInfo.Create(directory, arguments));
        try
        {
            using var output = new MemoryStream();
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.StandardOutput.BaseStream.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
            var message = await error.ConfigureAwait(false);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return process.ExitCode == 0
                ? output.ToArray()
                : throw new GitHubAppException(string.Create(CultureInfo.InvariantCulture, $"git {arguments[0]} failed with exit code {process.ExitCode}: {message.Trim()}"));
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    private static Process Start(ProcessStartInfo startInfo) =>
        Process.Start(startInfo) ?? throw new GitHubAppException("git could not be started.");
}
