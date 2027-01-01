using System.Diagnostics;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Stands for <c>git</c>: gives one answer to every call and keeps the last call.</summary>
/// <param name="exitCode">The exit code of the answer.</param>
/// <param name="output">The standard output of the answer.</param>
internal sealed class GitAnswer(int exitCode, string output)
{
    /// <summary>Gets the last call.</summary>
    public ProcessStartInfo? Call { get; private set; }

    /// <summary>Gets the standard input of the last call.</summary>
    public string? Input { get; private set; }

    /// <summary>Answers one call.</summary>
    public Task<CapturedProcessOutput> Ask(ProcessStartInfo startInfo, ReadOnlyMemory<byte> input, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Call = startInfo;
        Input = Encoding.UTF8.GetString(input.Span);
        return Task.FromResult(new CapturedProcessOutput(exitCode, Encoding.UTF8.GetBytes(output), string.Empty));
    }
}
