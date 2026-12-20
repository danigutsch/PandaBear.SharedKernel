namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the credentials of the Authentik section and runs its checks.</summary>
internal static class RecoveryAuthentikRun
{
    /// <summary>Runs the section.</summary>
    /// <param name="site">The declared section.</param>
    /// <param name="environment">The machine.</param>
    /// <param name="ct">The cancellation token.</param>
    public static async Task<IReadOnlyList<SmokeVerdict>> Run(RecoveryAuthentikSite site, RecoveryEnvironment environment, CancellationToken ct)
    {
        var (password, totp, secret) = (SmokeSecret.Read(environment.ReadSecret, site.PasswordReference), SmokeSecret.Read(environment.ReadSecret, site.TotpReference), SmokeSecret.Read(environment.ReadSecret, site.Application.SecretReference));
        if (RecoveryEnvironment.Missing((site.PasswordReference, password), (site.TotpReference, totp), (site.Application.SecretReference, secret)) is { } missing)
        {
            return [missing];
        }

        return RecoveryTotp.IsSecret(totp!)
            ? await environment.Use(site.Server, site.Address, async session => await new RecoveryAuthentikVerifier(session, site, password!, totp!, secret!, environment.Time.GetUtcNow, environment.Delay).Run(ct).ConfigureAwait(false)).ConfigureAwait(false)
            : [SmokeVerdict.Unproven($"the variable {site.TotpReference} does not hold a base32 authenticator secret, so the second factor was never tested")];
    }
}
