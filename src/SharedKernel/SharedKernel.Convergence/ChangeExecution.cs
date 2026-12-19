namespace SharedKernel.Convergence;

/// <summary>The disposition of one change in an apply run.</summary>
public sealed class ChangeExecution
{
    /// <summary>Creates the record of one change.</summary>
    internal ChangeExecution(string stepName, string description, ChangePrivilege privilege, ChangeOutcome outcome, string? detail)
    {
        StepName = stepName;
        Description = description;
        Privilege = privilege;
        Outcome = outcome;
        Detail = detail;
    }

    /// <summary>Gets the name of the step that planned the change.</summary>
    public string StepName { get; }

    /// <summary>Gets what the change does.</summary>
    public string Description { get; }

    /// <summary>Gets how the step said the change must be executed.</summary>
    public ChangePrivilege Privilege { get; }

    /// <summary>Gets what happened.</summary>
    public ChangeOutcome Outcome { get; }

    /// <summary>Gets the failure detail; <see langword="null"/> when the change was applied.</summary>
    public string? Detail { get; }
}
