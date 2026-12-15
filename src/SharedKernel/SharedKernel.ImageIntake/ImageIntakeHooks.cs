namespace SharedKernel.ImageIntake;

/// <summary>
/// Callbacks that let the host record telemetry without the intake knowing its metrics or logger. Both are optional and must
/// not throw; an exception from a callback propagates and fails the intake.
/// </summary>
public sealed record ImageIntakeHooks
{
    /// <summary>Gets the callback that receives a step and how long it took, whatever its result.</summary>
    public Action<ImageIntakeStage, TimeSpan>? StageCompleted { get; init; }

    /// <summary>
    /// Gets the callback that receives the exception of a scanner that threw, so the host can log its type. Log the type only: a
    /// scanner exception can carry scanner output.
    /// </summary>
    public Action<Exception>? ScannerFailed { get; init; }
}
