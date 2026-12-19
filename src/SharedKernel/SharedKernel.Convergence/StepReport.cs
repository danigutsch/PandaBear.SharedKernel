namespace SharedKernel.Convergence;

/// <summary>What a run saw and did for one step.</summary>
public sealed class StepReport
{
    /// <summary>Creates the report of one step.</summary>
    internal StepReport(string name, StepObservation observed, IReadOnlyList<ChangeExecution> executions, StepObservation? remaining)
    {
        Name = name;
        Observed = observed;
        Executions = executions;
        Remaining = remaining;
    }

    /// <summary>Gets the step's name.</summary>
    public string Name { get; }

    /// <summary>Gets the first observation of the step.</summary>
    public StepObservation Observed { get; }

    /// <summary>Gets the changes the run attempted, in order; empty for a preview.</summary>
    public IReadOnlyList<ChangeExecution> Executions { get; }

    /// <summary>Gets the observation after the changes were applied; <see langword="null"/> when nothing was applied.</summary>
    public StepObservation? Remaining { get; }
}
