namespace SharedKernel.AI.Agents;

/// <summary>What a lock file records about one skill.</summary>
/// <param name="Name">The name of the directory of the skill.</param>
/// <param name="Source">Where the skill was taken from, for example a repository.</param>
/// <param name="Commit">The commit it was taken at.</param>
/// <param name="Sha256">The SHA-256 of its content, as <see cref="SkillLock.Hash"/> counts it.</param>
public sealed record SkillLockEntry(string Name, string Source, string Commit, string Sha256);
