namespace SharedKernel.Inventory.Tool;

/// <summary>What apply would change so that the live accounts of the declared people match the declaration, and what it leaves alone.</summary>
/// <param name="Create">The declared people who have no account.</param>
/// <param name="Update">The accounts whose name, address or active state differ.</param>
/// <param name="Groups">The accounts whose memberships differ.</param>
/// <param name="NeedsPassword">The declared people who have not chosen a password yet and will receive a set-password link.</param>
/// <param name="Undeclared">The live accounts that nobody declared. They are reported and never touched.</param>
internal sealed record AuthentikPeoplePlan(IReadOnlyList<AuthentikPerson> Create, IReadOnlyList<AuthentikFieldChange> Update, IReadOnlyList<AuthentikGroupChange> Groups,
    IReadOnlyList<string> NeedsPassword, IReadOnlyList<AuthentikAccount> Undeclared)
{
    /// <summary>Gets a value indicating whether the live state already matches the declaration.</summary>
    internal bool Converged => Create.Count == 0 && Update.Count == 0 && Groups.Count == 0;
}
