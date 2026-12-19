using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Agents;

/// <summary>What an agent should do, and with what.</summary>
/// <param name="Name">A short name for the kind of work, such as <c>review</c>. Traces show it.</param>
/// <param name="Instructions">The rules of the agent, which weigh more than the prompt.</param>
/// <param name="Prompt">The task.</param>
public sealed record AgentAssignment(string Name, string Instructions, string Prompt)
{
    /// <summary>Gets the tools it can use, such as those of <see cref="AgentTools"/>.</summary>
    public IReadOnlyList<AIFunction> Tools { get; init; } = [];

    /// <summary>Gets the skills it can load, or <see langword="null"/>.</summary>
    public AgentSkills? Skills { get; init; }

    /// <summary>Gets the limits.</summary>
    public AgentLimits Limits { get; init; } = new();
}
