namespace SharedKernel.DevContainers;

/// <summary>What one command that runs within resource limits needs.</summary>
/// <param name="WorkingDirectory">The existing absolute working directory of the command.</param>
/// <param name="ScratchDirectory">The existing absolute directory that is measured and that the command gets as <c>TMPDIR</c>.</param>
/// <param name="ReportPath">The absolute path of the new JSON report.</param>
/// <param name="Limits">The limits that stop the command.</param>
/// <param name="SampleInterval">The time between two measurements.</param>
/// <param name="Command">The trusted executable and its literal arguments.</param>
public sealed record ResourceBudgetOptions(
    string WorkingDirectory,
    string ScratchDirectory,
    string ReportPath,
    ResourceBudgetLimits Limits,
    TimeSpan SampleInterval,
    IReadOnlyList<string> Command)
{
    /// <summary>Gets whether nested isolated Podman commands may remove their private engines before the command is stopped.</summary>
    public bool CooperativePodmanCleanup { get; init; }
}
