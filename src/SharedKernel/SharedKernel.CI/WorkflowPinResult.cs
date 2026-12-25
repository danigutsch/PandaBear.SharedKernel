namespace SharedKernel.CI;

/// <summary>What <see cref="WorkflowPins.Verify"/> found in the workflow files of a checkout.</summary>
/// <param name="files">The number of workflow and action files read.</param>
/// <param name="problems">One line for each refused pin or unreadable file, as <c>path:line: message</c>.</param>
public sealed class WorkflowPinResult(int files, IReadOnlyList<string> problems)
{
    /// <summary>Gets the number of workflow and action files read.</summary>
    public int Files { get; } = files;

    /// <summary>Gets one line for each refused pin or unreadable file, as <c>path:line: message</c>.</summary>
    public IReadOnlyList<string> Problems { get; } = problems;
}
