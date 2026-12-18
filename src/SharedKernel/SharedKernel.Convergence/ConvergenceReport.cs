namespace SharedKernel.Convergence;

/// <summary>The result of a convergence run.</summary>
public sealed class ConvergenceReport
{
    /// <summary>Creates the report of a run.</summary>
    internal ConvergenceReport(bool applyRequested, IReadOnlyList<StepReport> steps, int plannedCount, bool isBlocked, bool isComplete)
    {
        ApplyRequested = applyRequested;
        Steps = steps;
        PlannedCount = plannedCount;
        IsBlocked = isBlocked;
        IsComplete = isComplete;
    }

    /// <summary>Gets a value indicating whether the run was asked to apply changes.</summary>
    public bool ApplyRequested { get; }

    /// <summary>Gets the report of each observed step, in order.</summary>
    public IReadOnlyList<StepReport> Steps { get; }

    /// <summary>Gets the number of changes the first observation of every observed step planned. After an apply it still counts them; use <see cref="IsComplete"/> to know whether anything is left.</summary>
    public int PlannedCount { get; }

    /// <summary>Gets a value indicating whether a step could not be observed yet.</summary>
    public bool IsBlocked { get; }

    /// <summary>Gets a value indicating whether every observed step ended in the desired state.</summary>
    public bool IsComplete { get; }
}
