using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The verdict of one check: what was proven, what is wrong, or why nothing is known.</summary>
/// <param name="ExitCode">What the verdict means for the command: one of the <see cref="ToolExitCodes"/>.</param>
/// <param name="Message">The line to print, without its <c>OK</c>, <c>FAIL</c> or <c>UNPROVEN</c> prefix.</param>
internal sealed record SmokeVerdict(int ExitCode, string Message)
{
    /// <summary>Gets a value indicating whether the check proved what it claims.</summary>
    internal bool Passed => ExitCode == ToolExitCodes.Success;

    /// <summary>Creates a passing verdict.</summary>
    internal static SmokeVerdict Pass(string message) => new(ToolExitCodes.Success, message);

    /// <summary>Creates a failing verdict: the check had an answer, and the answer is wrong.</summary>
    internal static SmokeVerdict Fail(string message) => new(ToolExitCodes.Failed, message);

    /// <summary>Creates a verdict for a check without an answer, or with one that says nothing about what was asked. It never counts as a pass.</summary>
    internal static SmokeVerdict Unproven(string message) => new(ToolExitCodes.NoResult, message);
}
