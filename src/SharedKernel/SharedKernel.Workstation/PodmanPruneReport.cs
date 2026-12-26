namespace SharedKernel.Workstation;

/// <summary>The result of a Podman prune.</summary>
public sealed class PodmanPruneReport
{
    /// <summary>Creates a report.</summary>
    internal PodmanPruneReport(PodmanPruneOutcome outcome, string? detail = null)
    {
        Outcome = outcome;
        Detail = detail;
    }

    /// <summary>Gets how the prune ended.</summary>
    public PodmanPruneOutcome Outcome { get; }

    /// <summary>Gets why the prune was refused or failed, or <see langword="null"/>.</summary>
    public string? Detail { get; }
}
