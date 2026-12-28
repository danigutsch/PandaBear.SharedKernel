namespace SharedKernel.AI.Agents;

/// <summary>A skill that the lock file does not vouch for.</summary>
/// <param name="Name">The name of the directory of the skill.</param>
/// <param name="Reason">Why it is refused.</param>
public sealed record SkillLockProblem(string Name, string Reason);
