using System.CommandLine;
using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Proves what a person depends on to sign in through Authentik, from outside: health, the login flow, forward authentication, each application's discovery
/// document and real authorization request, and the break-glass password through the real login flow. Every request is a GET except the flow executor
/// answers of the break-glass check. No redirect is followed, no check is retried, and a check that cannot run is a failure, never a pass.
/// </summary>
internal sealed class AuthentikSmokeOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    /// <summary>Registers <c>smoke</c> under <paramref name="parent"/>.</summary>
    internal static void AddCommand(Command parent, AuthentikSmokeOperator? operation = null)
    {
        var worker = operation ?? new();
        var site = SmokeOptions.Site("Private versioned declaration of the Authentik origin, its applications and the optional break-glass account.");
        var timeout = SmokeOptions.Timeout();
        var smoke = new Command("smoke", "Prove health, the login flow, discovery, a real authorization request and the break-glass login. Makes no change; exits 1 on any failure.") { site, timeout };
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
        var client = new SmokeClient(http, TimeSpan.FromSeconds(seconds), "inventory-authentik-smoke");
        var probe = new AuthentikSmokeProbe(client, site.Server);
        var report = new SmokeReport(io, ct);
        foreach (var health in new[] { "/-/health/live/", "/-/health/ready/" })
        {
            await report.Add(await probe.Health(health, ct).ConfigureAwait(false)).ConfigureAwait(false);
        }

        await report.Add(await probe.LoginFlow(ct).ConfigureAwait(false)).ConfigureAwait(false);
        foreach (var host in site.ForwardAuth)
        {
            await report.Add(await probe.ForwardAuth(host, ct).ConfigureAwait(false)).ConfigureAwait(false);
        }

        foreach (var application in site.Applications)
        {
            await report.Add(await SmokeDiscovery.Check(client, site.Server, application.Slug, ct).ConfigureAwait(false)).ConfigureAwait(false);
        }

        foreach (var application in site.Applications)
        {
            await report.Add(await probe.Authorize(application, ct).ConfigureAwait(false)).ConfigureAwait(false);
        }

        if (site.BreakGlass is { } account)
        {
            await report.Add(await BreakGlass(client, probe, site, account, ct).ConfigureAwait(false)).ConfigureAwait(false);
        }

        if (site.StoreProofs is { } proofs)
        {
            await StoreProofRunner.Run(proofs, handler, readSecret ?? Environment.GetEnvironmentVariable, TimeSpan.FromSeconds(seconds), report, ct).ConfigureAwait(false);
        }

        return report.ExitCode;
    }

    private async Task<SmokeVerdict> BreakGlass(SmokeClient client, AuthentikSmokeProbe probe, AuthentikSmokeSite site, SmokeBreakGlass account, CancellationToken ct)
    {
        var password = SmokeSecret.Read(readSecret ?? Environment.GetEnvironmentVariable, account.PasswordReference);
        return password is null
            ? SmokeVerdict.Fail($"UNPROVEN: the {account.User} login was never tested: the variable {account.PasswordReference} is not set or is a placeholder")
            : await new AuthentikLoginProbe(client, probe, site.Server, account, password).Run(ct).ConfigureAwait(false);
    }

    private static async Task<AuthentikSmokeSite?> ReadSite(InvocationConfiguration io, string path, CancellationToken ct)
    {
        try
        {
            return await AuthentikSmokeSite.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException or DecoderFallbackException)
        {
            await io.Error.WriteLineAsync((ex is FormatException ? "Invalid Authentik smoke declaration: " + ex.Message : "Invalid Authentik smoke declaration.").AsMemory(), ct).ConfigureAwait(false);
            return null;
        }
    }
}
