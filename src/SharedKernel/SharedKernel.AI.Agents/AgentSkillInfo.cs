namespace SharedKernel.AI.Agents;

/// <summary>What is known about a skill before an agent loads it.</summary>
/// <param name="Name">The name of the skill.</param>
/// <param name="Description">What the skill says it is for.</param>
/// <param name="Source">The name of the place it comes from.</param>
/// <param name="Directory">The directory of the skill.</param>
/// <param name="Metadata">The metadata of its <c>SKILL.md</c>. Keys are compared without case.</param>
public sealed record AgentSkillInfo(string Name, string Description, string Source, string Directory, IReadOnlyDictionary<string, string> Metadata)
{
    /// <summary>Gets the name of the earlier place that has a skill of this name, so that this one is never offered.</summary>
    public string? ShadowedBy { get; init; }
}
