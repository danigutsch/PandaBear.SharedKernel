namespace SharedKernel.AI.Agents;

/// <summary>The skills of a directory that match its lock file, and the ones that do not.</summary>
/// <param name="Verified">The names of the skills whose content matches. Give them to <see cref="AgentSkillSource.Only"/>.</param>
/// <param name="Refused">The skills that must not be loaded, in the order of their names.</param>
/// <param name="Entries">What the lock file records, in the order of names.</param>
public sealed record SkillLockResult(IReadOnlySet<string> Verified, IReadOnlyList<SkillLockProblem> Refused, IReadOnlyList<SkillLockEntry> Entries);
