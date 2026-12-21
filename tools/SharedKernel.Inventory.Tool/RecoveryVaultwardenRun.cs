namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the API key of the Vaultwarden section and runs its checks.</summary>
internal static class RecoveryVaultwardenRun
{
    /// <summary>Runs the section.</summary>
    /// <param name="site">The declared section.</param>
    /// <param name="environment">The machine.</param>
    /// <param name="ct">The cancellation token.</param>
    public static async Task<IReadOnlyList<SmokeVerdict>> Run(RecoveryVaultwardenSite site, RecoveryEnvironment environment, CancellationToken ct)
    {
        var key = SmokeSecret.Read(environment.ReadSecret, site.ApiKeyReference);
        return RecoveryEnvironment.Missing((site.ApiKeyReference, key)) is { } missing
            ? [missing]
            : await environment.Use(site.Server, site.Address, async session => await new RecoveryVaultwardenVerifier(session, site, key!).Run(ct).ConfigureAwait(false)).ConfigureAwait(false);
    }
}
