namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One request that reached the in-memory Jellyfin server.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Path">The path and query.</param>
/// <param name="Authorization">The authorization header, or <see langword="null"/>.</param>
/// <param name="Body">The request body, or an empty string.</param>
/// <param name="LegacyToken">Whether the request carried the legacy <c>X-Emby-Token</c> header.</param>
internal sealed record FakeJellyfinRequest(string Method, string Path, string? Authorization, string Body, bool LegacyToken = false)
{
    /// <summary>Gets a value indicating whether the request only reads or only signs in.</summary>
    internal bool IsRead => Method == "GET" || Path == "/Users/AuthenticateByName";
}
