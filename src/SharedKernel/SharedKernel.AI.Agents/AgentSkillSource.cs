namespace SharedKernel.AI.Agents;

/// <summary>One place that skills come from: a directory with one directory for each skill.</summary>
/// <param name="Name">The name of the place, which the list of skills and the filter show.</param>
/// <param name="Directory">The directory. Use one that the agent cannot change, or it could rewrite its own rules.</param>
public sealed record AgentSkillSource(string Name, string Directory)
{
    /// <summary>Gets the names of the skills that this place may give, or <see langword="null"/> for all of them.</summary>
    public IReadOnlySet<string>? Only { get; init; }
}
