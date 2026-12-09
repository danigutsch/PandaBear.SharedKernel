namespace SharedKernel.Inventory.Tool;

/// <summary>The people who belong in one team of one organization.</summary>
/// <param name="Organization">The organization name.</param>
/// <param name="Team">The team name, compared without regard to case.</param>
/// <param name="Members">The declared logins, unique without regard to case.</param>
/// <param name="Keys">The SSH public keys declared for people, each person once; the people need not be team members.</param>
internal sealed record ForgejoOwnersDeclaration(string Organization, string Team, IReadOnlyList<string> Members, IReadOnlyList<ForgejoPersonKeys> Keys);
