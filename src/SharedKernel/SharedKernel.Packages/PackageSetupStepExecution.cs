namespace SharedKernel.Packages;

/// <summary>The disposition of one step in an apply run.</summary>
public sealed class PackageSetupStepExecution
{
    /// <summary>Creates a step's execution record.</summary>
    internal PackageSetupStepExecution(PackageSetupStep step, PackageChangeOutcome outcome, string? detail)
    {
        Step = step;
        Outcome = outcome;
        Detail = detail;
    }

    /// <summary>Gets the step.</summary>
    public PackageSetupStep Step { get; }

    /// <summary>Gets the disposition of the step.</summary>
    public PackageChangeOutcome Outcome { get; }

    /// <summary>Gets any failure detail. It can include a program's own output, so escape it before printing.</summary>
    public string? Detail { get; }
}
