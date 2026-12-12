using SharedKernel.DispositionHold;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Counts hold checks and reports every scope as clear.</summary>
internal sealed class RecordingDispositionHoldGuard : IDispositionHoldGuard
{
    /// <summary>Gets the number of checks.</summary>
    public int Checks { get; private set; }

    /// <inheritdoc />
    public ValueTask<DispositionHoldDecision> Check(IReadOnlyCollection<DispositionScope> scopes, DateTimeOffset at, CancellationToken ct)
    {
        Checks++;
        return ValueTask.FromResult(DispositionHoldDecision.Clear);
    }
}
