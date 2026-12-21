namespace SharedKernel.Inventory.Tool;

/// <summary>An authenticated administrator session. It is a class, not a record, so that no generated text can ever print the token.</summary>
/// <remarks>Initializes a session.</remarks>
/// <param name="token">The access token.</param>
/// <param name="userId">The id of the signed-in user.</param>
/// <param name="name">The name that the server reports for the user, if any.</param>
/// <param name="isAdministrator">Whether the server reports the user as an administrator, if it reports a policy.</param>
internal sealed class JellyfinSession(string token, string userId, string? name = null, bool? isAdministrator = null)
{

    /// <summary>Gets the name of the signed-in user as the server reports it, or <see langword="null"/> when it reported none.</summary>
    public string? Name { get; } = name;

    /// <summary>Gets whether the server reports the signed-in user as an administrator, or <see langword="null"/> when it reported no policy.</summary>
    public bool? IsAdministrator { get; } = isAdministrator;

    /// <summary>Gets the access token.</summary>
    public string Token { get; } = token;

    /// <summary>Gets the id of the signed-in user.</summary>
    public string UserId { get; } = userId;

    /// <inheritdoc />
    public override string ToString() => "Jellyfin session";
}
