using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Forge;

/// <summary>Runs short <c>git</c> calls that take their input from the caller, such as a question for a credential.</summary>
public static class GitQuery
{
    private const int MaxAnswerBytes = 64 * 1024;

    /// <summary>Runs one <c>git</c> call within <see cref="GitStartInfo.Timeout"/> and returns its exit code and output.</summary>
    /// <param name="startInfo">The call, from <see cref="GitStartInfo"/>.</param>
    /// <param name="input">What the call reads from standard input.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>The exit code and at most 64 KiB of each output stream.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="startInfo"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The call cannot be started or does not answer in time.</exception>
    public static async Task<CapturedProcessOutput> Run(ProcessStartInfo startInfo, ReadOnlyMemory<byte> input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        try
        {
            return await new BoundedProcessRunner(GitStartInfo.Timeout).Capture(startInfo, input, MaxAnswerBytes, MaxAnswerBytes, ct).ConfigureAwait(false);
        }
        catch (TimeoutException exception)
        {
            throw new InvalidOperationException($"git {string.Join(' ', startInfo.ArgumentList.TakeLast(2))} did not answer in time: {exception.Message}", exception);
        }
    }
}
