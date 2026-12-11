using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Signs in as the administrator, and during a rotation moves the live password from the previous generation to the declared one.</summary>
internal sealed class JellyfinAdministratorSignIn(JellyfinApi api, JellyfinAdministrator administrator, string password, string? previous)
{
    /// <summary>Signs in with the declared password. When only the previous generation is live, signs in with that and, if <paramref name="converge"/> is set, changes the live password and signs in again.</summary>
    /// <remarks>A password that matches neither generation is a failure, never a reset.</remarks>
    /// <param name="converge">Whether a rotation in flight may be completed.</param>
    /// <param name="ct">Cancels the requests.</param>
    /// <exception cref="InvalidDataException">The server refuses both generations, or refuses the declared password after the change.</exception>
    internal async Task<(JellyfinSession Session, bool Rotating)> Open(bool converge, CancellationToken ct)
    {
        if (await api.SignIn(administrator.Name, password, ct).ConfigureAwait(false) is { } current)
        {
            return (Confirmed(current), false);
        }

        if (string.IsNullOrEmpty(previous) || previous == password)
        {
            throw Refused();
        }

        var old = await api.SignIn(administrator.Name, previous, ct).ConfigureAwait(false) ?? throw Refused();
        if (!converge)
        {
            return (Confirmed(old), true);
        }

        await api.Send(HttpMethod.Post, $"Users/{old.UserId}/Password", old, new JsonObject { ["CurrentPw"] = previous, ["NewPw"] = password }, ct).ConfigureAwait(false);
        return (Confirmed(await api.SignIn(administrator.Name, password, ct).ConfigureAwait(false) ?? throw Refused()), true);
    }

    /// <summary>Signs in with the declared password only, as the independent readback after a change.</summary>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="InvalidDataException">The server refuses the declared password.</exception>
    internal async Task<JellyfinSession> Readback(CancellationToken ct)
        => Confirmed(await api.SignIn(administrator.Name, password, ct).ConfigureAwait(false) ?? throw Refused());

    /// <exception cref="JellyfinRefusal">The signed-in account is not the declared administrator, or the server does not report it as an administrator.</exception>
    private JellyfinSession Confirmed(JellyfinSession session)
        => !string.Equals(session.Name, administrator.Name, StringComparison.OrdinalIgnoreCase)
            ? throw new JellyfinRefusal($"Refused: the Jellyfin sign-in for account '{administrator.Name}' returned a different account. Nothing was changed.")
            : session.IsAdministrator != true
                ? throw new JellyfinRefusal($"Refused: Jellyfin account '{administrator.Name}' is not an administrator, which every Jellyfin command needs (library folders, users and configuration all require elevation). Nothing was changed.")
                : session;

    private static InvalidDataException Refused() => new("Jellyfin refused the declared administrator credential. Nothing was changed by this sign-in.");
}
