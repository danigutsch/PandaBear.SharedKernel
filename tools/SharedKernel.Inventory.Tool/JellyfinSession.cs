namespace SharedKernel.Inventory.Tool;

/// <summary>An authenticated administrator session. It is a class, not a record, so that no generated text can ever print the token.</summary>
internal sealed class JellyfinSession
{
    /// <summary>Initializes a session.</summary>
    /// <param name="token">The access token.</param>
    /// <param name="userId">The id of the signed-in user.</param>
    /// <param name="name">The name that the server reports for the user, if any.</param>
    /// <param name="isAdministrator">Whether the server reports the user as an administrator, if it reports a policy.</param>
    internal JellyfinSession(string token, string userId, string? name = null, bool? isAdministrator = null)
    {
        Token = token;
        UserId = userId;
        Name = name;
        IsAdministrator = isAdministrator;
    }

    /// <summary>Gets the name of the signed-in user as the server reports it, or <see langword="null"/> when it reported none.</summary>
    internal string? Name { get; }

    /// <summary>Gets whether the server reports the signed-in user as an administrator, or <see langword="null"/> when it reported no policy.</summary>
    internal bool? IsAdministrator { get; }

    /// <summary>Gets the access token.</summary>
    internal string Token { get; }

    /// <summary>Gets the id of the signed-in user.</summary>
    internal string UserId { get; }

    /// <inheritdoc />
    public override string ToString() => "Jellyfin session";
}
