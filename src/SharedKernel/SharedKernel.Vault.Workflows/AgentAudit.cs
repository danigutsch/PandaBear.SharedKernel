using SharedKernel.Vault.Brief;
using SharedKernel.Vault.Merge;
using SharedKernel.Vault.Pipeline;

namespace SharedKernel.Vault.Workflows;

/// <summary>
/// What the agent decided: the decisions that took effect, the pre-accepted findings it rejected, and how many of its
/// decisions the decisions file overrides.
/// </summary>
/// <param name="decisions">Decisions of the user.</param>
/// <param name="agent">Decisions of the agent.</param>
/// <param name="result">Result of the merge.</param>
internal sealed class AgentAudit(MergeDecisions decisions, MergeDecisions agent, PipelineResult result)
{
    /// <summary>Gets the agent decisions that took effect.</summary>
    public MergeDecisions Applied { get; } = AgentDecisions.Effective(decisions, agent);

    /// <summary>Gets the pre-accepted findings that the agent rejected.</summary>
    public IReadOnlyList<ItemFindingDecisions> Rejected { get; } = AgentDecisions.RejectedByAgent(decisions, agent, result.Findings);

    /// <summary>Gets how many agent decisions took effect.</summary>
    public int AppliedCount => Applied.Groups.Sum(group => group.Choices.Count) + Applied.Findings.Sum(item => item.Choices.Count);

    /// <summary>Gets how many agent decisions the decisions file overrides.</summary>
    public int OverriddenCount =>
        agent.Groups.Sum(group => group.Choices.Count(choice => choice.Kind != FieldChoiceKind.Pending))
        + agent.Findings.Sum(item => item.Choices.Count(choice => choice.Decision != FindingDecision.Pending))
        - AppliedCount;
}
