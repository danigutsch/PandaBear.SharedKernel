namespace SharedKernel.Inventory.Tool;

/// <summary>Checks the shape of an external-endpoint token before it is sent, so that nothing in it can end a header or start another one.</summary>
internal static class HeartbeatToken
{
    /// <summary>Returns whether the token is 32 to 256 characters of letters, digits and <c>._~+/=-</c>.</summary>
    /// <param name="token">The token, or <see langword="null"/>.</param>
    internal static bool Valid(string? token)
        => token is { Length: >= 32 and <= 256 } && token.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '~' or '+' or '/' or '=' or '-');
}
