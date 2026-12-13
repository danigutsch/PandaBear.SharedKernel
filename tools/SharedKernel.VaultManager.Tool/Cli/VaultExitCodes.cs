using SharedKernel.Processes;

namespace SharedKernel.VaultManager.Tool.Cli;

/// <summary>The exit code that only the <c>vault</c> commands have, beside <see cref="ToolExitCodes"/>.</summary>
internal static class VaultExitCodes
{
    /// <summary>Fields or findings need a decision, so the merged vault was not written.</summary>
    public const int DecisionsNeeded = 3;
}
