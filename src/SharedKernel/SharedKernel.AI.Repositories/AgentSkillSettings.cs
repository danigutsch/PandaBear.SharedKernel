namespace SharedKernel.AI.Repositories;

/// <summary>What a repository says about the skills that coding agents are offered.</summary>
/// <param name="Disabled">The names of the skills that are not offered for this repository.</param>
public sealed record AgentSkillSettings(IReadOnlyList<string> Disabled);
