namespace SharedKernel.Inventory.Tool;

/// <summary>An authenticated administrator session. It is a class, not a record, so that no generated text can ever print the token.</summary>
internal sealed class JellyfinSession
{
    /// <summary>Initializes a session.</summary>
    /// <param name="token">The access token.</param>
    /// <param name="userId">The id of the signed-in user.</param>
    internal JellyfinSession(string token, string userId)
    {
        Token = token;
        UserId = userId;
    }

    /// <summary>Gets the access token.</summary>
    internal string Token { get; }

    /// <summary>Gets the id of the signed-in user.</summary>
    internal string UserId { get; }

    /// <inheritdoc />
    public override string ToString() => "Jellyfin session";
}
