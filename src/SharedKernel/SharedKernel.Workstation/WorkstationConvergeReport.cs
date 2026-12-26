using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>What a run of <see cref="WorkstationConverge"/> saw and did. No text of it has the value of a secret.</summary>
public sealed class WorkstationConvergeReport
{
    /// <summary>Creates the report.</summary>
    internal WorkstationConvergeReport(ConvergenceReport run, ConvergenceReport? verification, IReadOnlyList<string> notes, string? credentialFailure)
    {
        Run = run;
        Verification = verification;
        Notes = notes;
        CredentialFailure = credentialFailure;
    }

    /// <summary>Gets the plan or the apply, with one step for each section that took part.</summary>
    public ConvergenceReport Run { get; }

    /// <summary>
    /// Gets the second observation of every section after an apply that ended complete, or <see langword="null"/>. A section that is not
    /// satisfied there was changed again by a later one or by another program.
    /// </summary>
    public ConvergenceReport? Verification { get; }

    /// <summary>Gets what the user should know: the notes of <see cref="HomeFilesStep.Notes"/>, and each declared section that did not take part.</summary>
    public IReadOnlyList<string> Notes { get; }

    /// <summary>Gets why <c>sudo</c> may still have cached credentials, or <see langword="null"/>. The run is not a success then.</summary>
    public string? CredentialFailure { get; }
}
