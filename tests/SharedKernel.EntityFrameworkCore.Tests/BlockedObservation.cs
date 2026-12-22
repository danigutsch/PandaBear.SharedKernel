namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>What happened when a write that a database lock blocked was canceled: whether the lock blocked it and whether the cancellation ended it.</summary>
/// <param name="Blocked">Whether the database reported the write as blocked by the lock.</param>
/// <param name="Canceled">Whether the canceled write ended with an <see cref="OperationCanceledException"/>.</param>
internal sealed record BlockedObservation(bool Blocked, bool Canceled)
{
    /// <summary>Verifies that the write was blocked and that the cancellation ended it.</summary>
    public void ShouldHaveBeenBlockedAndCanceled()
    {
        Blocked.ShouldBeTrue();
        Canceled.ShouldBeTrue();
    }
}
