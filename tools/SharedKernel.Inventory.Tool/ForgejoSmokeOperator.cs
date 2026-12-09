using System.CommandLine;
using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Proves what a person depends on to sign in to Forgejo, from outside: health, the sign-in page, anonymous metrics refusal, the identity provider's discovery
/// document and OIDC client credential, and the local break-glass password. Every request is a GET except one token request with a deliberately invalid code.
/// The OIDC half does not depend on the rest: with the provider down it fails by name, it is not skipped, and the other checks still run.
/// </summary>
internal sealed class ForgejoSmokeOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    /// <summary>Registers <c>smoke</c> under <paramref name="parent"/>.</summary>
    internal static void AddCommand(Command parent, ForgejoSmokeOperator? operation = null)
    {
        var worker = operation ?? new();
        var site = SmokeOptions.Site("Private versioned declaration of the Forgejo origin, its OIDC sign-in and the optional break-glass account.");
        var timeout = SmokeOptions.Timeout();
        var smoke = new Command("smoke", "Prove health, the sign-in page, the OIDC provider and client credential, and the break-glass login. Makes no change; exits 1 on any failure.") { site, timeout };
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
        var client = new SmokeClient(http, TimeSpan.FromSeconds(seconds), "inventory-forgejo-smoke");
        var probe = new ForgejoSmokeProbe(client, site.Server);
        var report = new SmokeReport(io, ct);
        await report.Add(await probe.Health(ct).ConfigureAwait(false)).ConfigureAwait(false);
        foreach (var verdict in await probe.SignIn(site.Oidc, ct).ConfigureAwait(false))
        {
            await report.Add(verdict).ConfigureAwait(false);
        }

        if (site.MetricsRequireBearer)
        {
            await report.Add(await probe.Metrics(ct).ConfigureAwait(false)).ConfigureAwait(false);
        }

        if (site.Oidc is { } oidc)
        {
            await Oidc(report, client, site, oidc, ct).ConfigureAwait(false);
        }

        if (site.BreakGlass is { } account)
        {
            var password = SmokeSecret.Read(readSecret ?? Environment.GetEnvironmentVariable, account.PasswordReference);
            await report.Add(password is null
                ? SmokeVerdict.Fail($"UNPROVEN: could not load the {account.User} password: the variable {account.PasswordReference} is not set or is a placeholder")
                : await probe.BreakGlass(account, password, ct).ConfigureAwait(false)).ConfigureAwait(false);
        }

        if (site.StoreProofs is { } proofs)
        {
            await StoreProofRunner.Run(proofs, handler, readSecret ?? Environment.GetEnvironmentVariable, TimeSpan.FromSeconds(seconds), report, ct).ConfigureAwait(false);
        }

        return report.ExitCode;
    }

    private async Task Oidc(SmokeReport report, SmokeClient client, ForgejoSmokeSite site, ForgejoSmokeOidc oidc, CancellationToken ct)
    {
        await report.Add(await SmokeDiscovery.Check(client, oidc.Provider, oidc.Slug, ct).ConfigureAwait(false)).ConfigureAwait(false);
        var secret = SmokeSecret.Read(readSecret ?? Environment.GetEnvironmentVariable, oidc.SecretReference);
        await report.Add(secret is null
            ? SmokeVerdict.Fail($"UNPROVEN: the OIDC client secret was never tested: the variable {oidc.SecretReference} is not set or is a placeholder")
            : await new ForgejoOidcProbe(client, site.Server).Credential(oidc, secret, ct).ConfigureAwait(false)).ConfigureAwait(false);
    }

    private static async Task<ForgejoSmokeSite?> ReadSite(InvocationConfiguration io, string path, CancellationToken ct)
    {
        try
        {
            return await ForgejoSmokeSite.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException or DecoderFallbackException)
        {
            await io.Error.WriteLineAsync((ex is FormatException ? "Invalid Forgejo smoke declaration: " + ex.Message : "Invalid Forgejo smoke declaration.").AsMemory(), ct).ConfigureAwait(false);
            return null;
        }
    }
}
