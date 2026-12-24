using System.Globalization;
using SharedKernel.Processes;

namespace SharedKernel.GitHubApp;

/// <summary>
/// Runs <c>git</c> as <see cref="GitStartInfo"/> describes it, without a prompt, a shell, or the host's credentials, through a
/// <see cref="BoundedProcessRunner"/> with the <see cref="GitStartInfo.Timeout"/> unless a caller gives another limit, and returns its exact output bytes.
/// </summary>
internal static class GitProcess
{
    /// <summary>The most standard output bytes of one call: the size above which GitHub refuses a file.</summary>
    internal const int MaxOutputBytes = 100 * 1024 * 1024;
    private const int MaxErrorBytes = 64 * 1024;

    /// <summary>Runs <c>git</c> in <paramref name="directory"/> and returns what it wrote to standard output.</summary>
    /// <exception cref="GitHubAppException">
    /// <c>git</c> cannot be found or started, runs longer than the time limit, writes more than a limit, or exits with a
    /// failure; the message of a failed exit carries its standard error.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    internal static async Task<byte[]> Run(string directory, IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
        await Run(directory, arguments, GitStartInfo.Timeout, cancellationToken).ConfigureAwait(false);

    /// <summary>Runs <c>git</c> with a time limit of its own, for a call that a hook, a signing program or the network can hold up.</summary>
    /// <exception cref="GitHubAppException">As for <see cref="Run(string, IReadOnlyList{string}, CancellationToken)"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    internal static async Task<byte[]> Run(string directory, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var output = await Capture(directory, arguments, ReadOnlyMemory<byte>.Empty, [], timeout, cancellationToken).ConfigureAwait(false);
        return output.ExitCode == 0 ? output.StandardOutput.ToArray() : throw Failure(arguments, output);
    }

    /// <summary>Runs <c>git</c> with standard input and variables of its own, and returns the output whatever the exit code is.</summary>
    /// <exception cref="GitHubAppException"><c>git</c> cannot be found or started, runs longer than <paramref name="timeout"/>, or writes more than a limit.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    internal static async Task<CapturedProcessOutput> Capture(
        string directory,
        IReadOnlyList<string> arguments,
        ReadOnlyMemory<byte> input,
        IReadOnlyList<(string Name, string Value)> variables,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        try
        {
            var startInfo = GitStartInfo.Create(directory, arguments);
            foreach (var (name, value) in variables)
            {
                startInfo.Environment[name] = value;
            }

            return await new BoundedProcessRunner(timeout).Capture(startInfo, input, MaxOutputBytes, MaxErrorBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
        {
            throw new GitHubAppException($"git {arguments[0]} could not run: {exception.Message}");
        }
    }

    /// <summary>Describes a failed exit, with the standard error.</summary>
    internal static GitHubAppException Failure(IReadOnlyList<string> arguments, CapturedProcessOutput output) =>
        new(string.Create(CultureInfo.InvariantCulture, $"git {arguments[0]} failed with exit code {output.ExitCode}: {output.StandardError.Trim()}"));
}
