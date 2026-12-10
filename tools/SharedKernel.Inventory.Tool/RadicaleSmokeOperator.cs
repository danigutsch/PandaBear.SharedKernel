using System.CommandLine;
using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Smoke-tests Radicale through its ingress, end to end: anonymous access is refused, discovery is Radicale's own redirect, and every declared account's login reads its home, each declared
/// collection, the shared collection and the shared canary through its link. Only GET and PROPFIND are sent, nothing is retried, and a check that cannot run is a failure.
/// </summary>
internal sealed class RadicaleSmokeOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    /// <summary>Registers <c>smoke</c> under <paramref name="parent"/>.</summary>
    /// <param name="parent">The <c>radicale</c> command.</param>
    /// <param name="operation">The operator to use, or <see langword="null"/> for the real transport and environment.</param>
    internal static void AddCommand(Command parent, RadicaleSmokeOperator? operation = null)
    {
        var worker = operation ?? new();
        var site = SmokeOptions.Site("Private versioned declaration of the Radicale origin, the shared collection, its link and canary, the collections of every home and the accounts.");
        var timeout = SmokeOptions.Timeout();
        var smoke = new Command("smoke", "Prove through the ingress that anonymous access is refused, discovery is Radicale's own redirect and every declared account reads its collections and the shared canary. Makes no change; exits 1 on any failure.") { site, timeout };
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
        var probe = new RadicaleSmokeProbe(new SmokeClient(http, TimeSpan.FromSeconds(seconds), "inventory-radicale-smoke"), site);
        var report = new SmokeReport(io, ct);
        await report.Add(await probe.Anonymous(ct).ConfigureAwait(false)).ConfigureAwait(false);
        await report.Add(await probe.Discovery(ct).ConfigureAwait(false)).ConfigureAwait(false);
        var read = readSecret ?? Environment.GetEnvironmentVariable;
        foreach (var account in site.Accounts)
        {
            if (SmokeSecret.Read(read, account.PasswordReference) is { } password)
            {
                await Account(report, probe, account, password, ct).ConfigureAwait(false);
            }
            else
            {
                await report.Add(SmokeVerdict.Fail($"UNPROVEN: the {account.User} login was never tested: the variable {account.PasswordReference} is not set or is a placeholder")).ConfigureAwait(false);
            }
        }

        return report.ExitCode;
    }

    private static async Task Account(SmokeReport report, RadicaleSmokeProbe probe, RadicaleSmokeAccount account, string password, CancellationToken ct)
    {
        foreach (var path in probe.Paths(account.User))
        {
            var (verdict, answered) = await probe.PropFind(path, account, password, ct).ConfigureAwait(false);
            await report.Add(verdict).ConfigureAwait(false);
            if (!answered)
            {
                return;
            }
        }

        await report.Add(await probe.Canary(account, password, ct).ConfigureAwait(false)).ConfigureAwait(false);
    }

    private static async Task<RadicaleSmokeSite?> ReadSite(InvocationConfiguration io, string path, CancellationToken ct)
    {
        try
        {
            return await RadicaleSmokeSite.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException or DecoderFallbackException)
        {
            await io.Error.WriteLineAsync((ex is FormatException ? "Invalid Radicale smoke declaration: " + ex.Message : "Invalid Radicale smoke declaration.").AsMemory(), ct).ConfigureAwait(false);
            return null;
        }
    }
}
