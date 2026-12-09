namespace SharedKernel.Inventory.Tool;

/// <summary>Everything a site declares about one Jellyfin server.</summary>
/// <param name="Origin">The origin that the tool talks to.</param>
/// <param name="DeviceId">The device identity under which the tool's sessions are listed on the server.</param>
/// <param name="Administrator">The administrator.</param>
/// <param name="Wizard">The startup wizard answers.</param>
/// <param name="Settings">The declared named configuration documents, possibly none.</param>
/// <param name="Roster">The declared ordinary accounts, or <see langword="null"/> when the site leaves accounts alone.</param>
/// <param name="Libraries">The declared libraries, possibly none.</param>
internal sealed record JellyfinSite(Uri Origin, string DeviceId, JellyfinAdministrator Administrator, JellyfinWizard Wizard,
    IReadOnlyList<JellyfinSettings> Settings, JellyfinRoster? Roster, IReadOnlyList<JellyfinLibrary> Libraries)
{
    /// <summary>Gets the names of the environment variables that the site needs, the administrator's first.</summary>
    internal IEnumerable<string> References
        => new[] { Administrator.PasswordRef }.Concat(Roster?.Accounts.Select(static account => account.PasswordRef) ?? []);
}
