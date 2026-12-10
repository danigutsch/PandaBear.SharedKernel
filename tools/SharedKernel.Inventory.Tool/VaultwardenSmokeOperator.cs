using System.CommandLine;
using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Proves what a person depends on to use Vaultwarden, from outside: that it is alive, that the vault cannot be framed while the two-step prompt still can, that
/// the security keys still bind to the served host, that single sign-on is on, that registration is closed and that the identity provider's discovery document is the
/// declared one. It needs no credential. Every request is a GET except the one registration probe, which is refused or reported.
/// </summary>
internal sealed class VaultwardenSmokeOperator(Func<HttpMessageHandler>? openTransport = null)
{
    /// <summary>Registers <c>smoke</c> under <paramref name="parent"/>.</summary>
    internal static void AddCommand(Command parent, VaultwardenSmokeOperator? operation = null)
    {
        var worker = operation ?? new();
        var site = SmokeOptions.Site("Private versioned declaration of the vault origin, its single sign-on application and the optional security-key host.");
        var timeout = SmokeOptions.Timeout();
        var smoke = new Command("smoke", "Prove the vault is alive, framing headers, security-key host, single sign-on, closed registration and the issuer. Makes no change; exits 1 on any failure.") { site, timeout };
        smoke.SetAction(async (parsed, ct) =>
        {
            var seconds = parsed.GetValue(timeout);
            if (!SmokeOptions.Valid(seconds))
            {
                await parsed.InvocationConfiguration.Error.WriteLineAsync("Supply a finite per-request timeout inside the supported timer range.".AsMemory(), ct).ConfigureAwait(false);
                return 1;
            }

            return await worker.Verify(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), seconds, ct).ConfigureAwait(false);
        });
        parent.Subcommands.Add(smoke);
    }

    private async Task<int> Verify(InvocationConfiguration io, string path, double seconds, CancellationToken ct)
    {
        var site = await ReadSite(io, path, ct).ConfigureAwait(false);
        if (site is null)
        {
            return 1;
        }

        using var handler = (openTransport ?? DnsRecordOperator.Transport)();
        using var http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        var client = new SmokeClient(http, TimeSpan.FromSeconds(seconds), "inventory-vaultwarden-smoke");
        var probe = new VaultwardenSmokeProbe(client, site.Server);
        var report = new SmokeReport(io, ct);
        await report.Add(await probe.Alive(ct).ConfigureAwait(false)).ConfigureAwait(false);
        await report.Add(await probe.ClickjackingGuard(ct).ConfigureAwait(false)).ConfigureAwait(false);
        await report.Add(await probe.ConnectorIsFramable(ct).ConfigureAwait(false)).ConfigureAwait(false);
        if (site.WebauthnRpId is { } anchor)
        {
            await report.Add(await probe.RpId(anchor, ct).ConfigureAwait(false)).ConfigureAwait(false);
        }

        await report.Add(await probe.SsoEnabled(ct).ConfigureAwait(false)).ConfigureAwait(false);
        await report.Add(await probe.RegistrationRefused(ct).ConfigureAwait(false)).ConfigureAwait(false);
        await report.Add(await SmokeDiscovery.Check(client, site.Sso.Provider, site.Sso.Slug, ct).ConfigureAwait(false)).ConfigureAwait(false);
        return report.ExitCode;
    }

    private static async Task<VaultwardenSmokeSite?> ReadSite(InvocationConfiguration io, string path, CancellationToken ct)
    {
        try
        {
            return await VaultwardenSmokeSite.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException or DecoderFallbackException)
        {
            await io.Error.WriteLineAsync((ex is FormatException ? "Invalid Vaultwarden smoke declaration: " + ex.Message : "Invalid Vaultwarden smoke declaration.").AsMemory(), ct).ConfigureAwait(false);
            return null;
        }
    }
}
