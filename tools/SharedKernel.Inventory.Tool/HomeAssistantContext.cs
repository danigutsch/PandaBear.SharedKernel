namespace SharedKernel.Inventory.Tool;

/// <summary>What one reconciliation may use: the validated site, its logins, the transport and the environment credentials.</summary>
/// <param name="Site">The completely validated declaration.</param>
/// <param name="Api">The login-flow client that revokes every grant it obtains.</param>
/// <param name="Http">The HTTP client of the same transport.</param>
/// <param name="Output">The operator transcript, which never receives a credential or a grant.</param>
/// <param name="Secret">Reads the environment variable that a declaration names.</param>
/// <param name="Polling">How long to wait for an appliance that restarts.</param>
internal sealed record HomeAssistantContext(HomeAssistantSite Site, HomeAssistantApi Api, HttpClient Http, TextWriter Output, Func<string, string?> Secret, HomeAssistantPolling Polling)
{
    /// <summary>Reads a declared credential and refuses an absent or empty one instead of inventing a value.</summary>
    /// <exception cref="InvalidDataException">The environment variable is not set.</exception>
    internal string Credential(string reference)
        => Secret(reference) is { Length: > 0 } value ? value : throw new InvalidDataException("A site credential is missing.");
}
