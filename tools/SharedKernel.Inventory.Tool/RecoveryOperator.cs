using System.CommandLine;
using System.Net;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Reads existing test identities and data through a recovered service, and never provisions a user: the sign-in of an Authentik test identity with its enrolled authenticator and the
/// code exchange of one application, or the vault item of a Vaultwarden test account. OpenCloud is read by <c>opencloud restore verify</c>. Every credential is a named reference that the
/// environment or the credentials document supplies, and nothing is printed that came from a credential, a cookie, a token or the vault.
/// </summary>
internal sealed class RecoveryOperator(Func<Uri, IPAddress?, HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null, TimeProvider? time = null, Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    /// <summary>Registers <c>verify</c> under <paramref name="parent"/>.</summary>
    public static void AddCommand(Command parent, RecoveryOperator? operation = null)
    {
        var worker = operation ?? new();
        var site = new SiteOption("Private versioned declaration of the existing test identities and data that are read.");
        var service = new Option<string>("--service") { Required = true, Description = "The recovered service to read: authentik or vaultwarden. OpenCloud is read by 'opencloud restore verify'." };
        service.AcceptOnlyFromAmong("authentik", "vaultwarden");
        var timeout = new NumberOption<double>("--timeout", "Deadline in seconds for each request.") { DefaultValueFactory = _ => 20 };
        var verify = new Command("verify", "Read the declared test identity and data through the recovered service. Provisions nothing; exits 1 when a check failed and 2 when one could not be proven.") { site, service, timeout };
        verify.SetAction(async (parsed, ct) =>
        {
            var seconds = parsed.GetValue(timeout);
            if (!SmokeOptions.Valid(seconds))
            {
                await parsed.InvocationConfiguration.Error.WriteLineAsync("Supply a finite per-request timeout inside the supported timer range.".AsMemory(), ct).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }

            return await worker.Verify(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), parsed.GetRequiredValue(service), seconds, ct).ConfigureAwait(false);
        });
        parent.Subcommands.Add(verify);
    }

    private async Task<int> Verify(InvocationConfiguration io, string path, string service, double seconds, CancellationToken ct)
    {
        var site = await ReadSite(io, path, ct).ConfigureAwait(false);
        if (site is null)
        {
            return ToolExitCodes.NoResult;
        }

        var clock = time ?? TimeProvider.System;
        var environment = new RecoveryEnvironment(openTransport ?? RecoveryTransport.Open, readSecret ?? SiteCustody.Read, clock, delay ?? (async (wait, token) => await Task.Delay(wait, clock, token).ConfigureAwait(false)), seconds);
        var verdicts = (service, site) switch
        {
            ("authentik", { Authentik: { } authentik }) => await RecoveryAuthentikRun.Run(authentik, environment, ct).ConfigureAwait(false),
            ("vaultwarden", { Vaultwarden: { } vault }) => await RecoveryVaultwardenRun.Run(vault, environment, ct).ConfigureAwait(false),
            _ => null
        };
        if (verdicts is null)
        {
            await io.Error.WriteLineAsync($"The declaration has no {service} section.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var report = new SmokeReport(io, ct);
        foreach (var verdict in verdicts)
        {
            await report.Add(verdict).ConfigureAwait(false);
        }

        return report.ExitCode;
    }

    private static async Task<RecoverySite?> ReadSite(InvocationConfiguration io, string path, CancellationToken ct)
    {
        try
        {
            return await RecoverySite.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            await io.Error.WriteLineAsync(InputFailure.Message("recovery declaration", ex).AsMemory(), ct).ConfigureAwait(false);
            return null;
        }
    }
}
