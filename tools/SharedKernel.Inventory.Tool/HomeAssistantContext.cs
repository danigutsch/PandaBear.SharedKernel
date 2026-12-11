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
    /// <summary>Signs in as the declared account of a role and returns the grant; the privilege check happens when a session or <see cref="Authenticate"/> confirms it.</summary>
    /// <exception cref="InvalidDataException">The site declares no account for the role, or the password is missing, or the login was refused.</exception>
    internal async Task<string> Login(HomeAssistantRole role, CancellationToken ct)
    {
        var account = Site.Account(role);
        return await Api.Login(account.Username, Credential(account.PasswordRef), ct).ConfigureAwait(false);
    }

    /// <summary>Signs in as the declared account of a role and refuses it before any command unless it is that account with exactly that privilege.</summary>
    /// <exception cref="HomeAssistantRefusal">The account is not the declared one or its privilege does not fit the role.</exception>
    internal async Task<string> Authenticate(HomeAssistantRole role, CancellationToken ct)
    {
        var token = await Login(role, ct).ConfigureAwait(false);
        var session = await HomeAssistantSession.Open(Site, token, role, ct).ConfigureAwait(false);
        await using (session.ConfigureAwait(false))
        {
            return token;
        }
    }

    /// <summary>Reads a declared credential and refuses an absent or empty one instead of inventing a value.</summary>
    /// <exception cref="InvalidDataException">The environment variable is not set.</exception>
    internal string Credential(string reference)
        => Secret(reference) is { Length: > 0 } value ? value : throw new InvalidDataException("A site credential is missing.");
}
