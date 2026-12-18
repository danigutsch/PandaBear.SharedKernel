namespace SharedKernel.Convergence;

/// <summary>What observing a step found.</summary>
public enum ObservationKind
{
    /// <summary>The step is already in the desired state.</summary>
    Satisfied,

    /// <summary>The step needs the changes it planned.</summary>
    Changes,

    /// <summary>The step cannot be observed until an earlier step has been applied.</summary>
    Blocked,
}
