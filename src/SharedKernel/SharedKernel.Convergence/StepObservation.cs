namespace SharedKernel.Convergence;

/// <summary>What observing a step found: already satisfied, a list of planned changes, or blocked on an earlier step.</summary>
public sealed class StepObservation
{
    private static readonly StepObservation SatisfiedObservation = new(ObservationKind.Satisfied, [], null);

    /// <summary>Creates an observation.</summary>
    private StepObservation(ObservationKind kind, IReadOnlyList<PlannedChange> plannedChanges, string? reason)
    {
        Kind = kind;
        PlannedChanges = plannedChanges;
        Reason = reason;
    }

    /// <summary>Gets what the observation found.</summary>
    public ObservationKind Kind { get; }

    /// <summary>Gets the planned changes; empty unless <see cref="Kind"/> is <see cref="ObservationKind.Changes"/>.</summary>
    public IReadOnlyList<PlannedChange> PlannedChanges { get; }

    /// <summary>Gets why the step is blocked; <see langword="null"/> unless <see cref="Kind"/> is <see cref="ObservationKind.Blocked"/>.</summary>
    public string? Reason { get; }

    /// <summary>Returns the observation of a step that is already in the desired state.</summary>
    /// <returns>The satisfied observation.</returns>
    public static StepObservation Satisfied() => SatisfiedObservation;

    /// <summary>Returns the observation of a step that needs changes.</summary>
    /// <param name="changes">The changes, in the order they must be applied.</param>
    /// <returns>The observation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="changes"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="changes"/> is empty or contains <see langword="null"/>.</exception>
    public static StepObservation Changes(IReadOnlyList<PlannedChange> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        if (changes.Count == 0 || changes.Any(static change => change is null))
        {
            throw new ArgumentException("A step with changes needs at least one planned change, and none may be null.", nameof(changes));
        }

        return new StepObservation(ObservationKind.Changes, Array.AsReadOnly(changes.ToArray()), null);
    }

    /// <summary>Returns the observation of a step that cannot be observed until an earlier step has been applied.</summary>
    /// <param name="reason">Why the step is blocked.</param>
    /// <returns>The observation.</returns>
    /// <exception cref="ArgumentException"><paramref name="reason"/> is null or blank.</exception>
    public static StepObservation Blocked(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new StepObservation(ObservationKind.Blocked, [], reason);
    }
}
