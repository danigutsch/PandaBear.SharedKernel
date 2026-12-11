using System.CommandLine;
using System.Security.Cryptography;

namespace SharedKernel.Inventory.Tool;

/// <summary>Mints and verifies the view-only Technitium token that a metrics scrape presents.</summary>
/// <remarks>
/// A token never expires and carries the full rights of its user, so it is minted under a dedicated user. It is kept only after it reads the
/// metrics endpoint and is refused on Settings and Administration. Otherwise the token and the user created by this run are removed.
/// The token goes to an owner-only file that must not exist yet; it is never written to standard output, standard error or a URL.
/// </remarks>
internal sealed class MetricsTokenOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null, Func<string>? newPassword = null)
{
    /// <summary>Adds the <c>verify</c> and <c>mint</c> commands.</summary>
    internal static void AddCommands(Command parent, MetricsTokenOperator? operation = null)
    {
        var controller = operation ?? new();
        var verifySite = new Option<string>("--site") { Required = true, Description = "Private versioned metrics token declaration." };
        var reference = new Option<string>("--token-env") { DefaultValueFactory = _ => "TECHNITIUM_METRICS_TOKEN", Description = "Environment variable holding the token to verify." };
        var verify = new Command("verify", "Require that the token reads metrics and is refused Settings and Administration.") { verifySite, reference };
        verify.SetAction((args, ct) => controller.Verify(args.InvocationConfiguration, args.GetRequiredValue(verifySite), args.GetValue(reference), ct));
        var mintSite = new Option<string>("--site") { Required = true, Description = "Private versioned metrics token declaration." };
        var output = MintDestination.OutputOption("token");
        var store = MintDestination.StoreOption("token");
        var mint = new Command("mint", "Create the dedicated user and token, prove it is view-only and write it to the output file or the store.") { mintSite, output, store };
        mint.SetAction((args, ct) => controller.Mint(args.InvocationConfiguration, args.GetRequiredValue(mintSite), MintDestination.Read(args, output, store), ct));
        parent.Subcommands.Add(verify);
        parent.Subcommands.Add(mint);
    }

    private async Task<int> Verify(InvocationConfiguration io, string path, string? reference, CancellationToken ct)
    {
        var site = await Declaration(io, path, ct).ConfigureAwait(false);
        if (site is null)
        {
            return 1;
        }

        var token = string.IsNullOrWhiteSpace(reference) || reference.Contains('=', StringComparison.Ordinal) ? null : (readSecret ?? SiteCustody.Read)(reference);
        if (string.IsNullOrEmpty(token))
        {
            await io.Error.WriteLineAsync("MISSING The token environment reference is unset or empty.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        try
        {
            using var handler = (openTransport ?? DnsRecordOperator.Transport)();
            using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = site.Admin.Origin };
            var failure = await Prove(new(http), token, ct).ConfigureAwait(false);
            await (failure is null ? io.Output : io.Error).WriteLineAsync((failure ?? "OK The token reads metrics and is refused Settings and Administration.").AsMemory(), ct).ConfigureAwait(false);
            return failure is null ? 0 : 1;
        }
        catch (Exception ex) when (DnsRecordOperator.IsOperationFailure(ex, ct))
        {
            await io.Error.WriteLineAsync("FAIL Technitium did not give a recognisable answer, so the token's rights were not measured.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }
    }

    private async Task<int> Mint(InvocationConfiguration io, string path, MintDestination destination, CancellationToken ct)
    {
        var site = await Declaration(io, path, ct).ConfigureAwait(false);
        if (site is null)
        {
            return 1;
        }

        var unusable = destination.Problem ?? await destination.Preflight(ct).ConfigureAwait(false);
        if (unusable is not null)
        {
            await io.Error.WriteLineAsync(unusable.AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var password = (readSecret ?? SiteCustody.Read)(site.Admin.PasswordRef);
        if (string.IsNullOrEmpty(password))
        {
            await io.Error.WriteLineAsync("A site credential is missing.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        try
        {
            using var handler = (openTransport ?? DnsRecordOperator.Transport)();
            using var http = new HttpClient(handler, disposeHandler: false) { BaseAddress = site.Admin.Origin };
            using var open = new HttpClient(handler, disposeHandler: false) { BaseAddress = site.Admin.Origin };
            var session = new TechnitiumApi(http);
            await session.LoginAsAdministrator(site.Admin.User, password, ct).ConfigureAwait(false);
            try
            {
                return await Create(io, new(session, new(open)), new(http), site, destination, ct).ConfigureAwait(false);
            }
            finally
            {
                await session.Logout(CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (DnsRecordOperator.IsOperationFailure(ex, ct))
        {
            await io.Error.WriteLineAsync("FAIL Technitium did not complete the metrics token request. Nothing was kept; check the console for a leftover user.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }
    }

    private async Task<int> Create(InvocationConfiguration io, MetricsTokenApi api, MetricsTokenProbe probe, MetricsTokenDeclaration site, MintDestination destination, CancellationToken ct)
    {
        // The new user's password is never kept, so an existing user can never be minted for again.
        if (await api.UserExists(site.User, ct).ConfigureAwait(false))
        {
            await io.Error.WriteLineAsync($"FAIL User '{site.User}' exists and its password was never kept. Delete it in the administration console and run again.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        string? token = null;
        var created = false;
        var kept = false;
        try
        {
            var secret = (newPassword ?? RandomPassword)();
            await api.CreateUser(site.User, secret, ct).ConfigureAwait(false);
            created = true;
            await api.AllowDashboardView(site.User, ct).ConfigureAwait(false);
            token = await api.CreateToken(site.User, secret, site.TokenName, ct).ConfigureAwait(false);
            if (await Prove(probe, token, ct).ConfigureAwait(false) is { } failure)
            {
                await io.Error.WriteLineAsync(("FAIL " + failure + " The token was not kept.").AsMemory(), ct).ConfigureAwait(false);
                return 1;
            }

            await destination.Deliver(token, ct).ConfigureAwait(false);
            kept = true;
        }
        finally
        {
            if (!kept && created)
            {
                await Discard(io, api, site.User, token).ConfigureAwait(false);
            }
        }

        await io.Output.WriteLineAsync($"OK The token reads metrics, is refused Settings and Administration and was written to {destination.Where}.".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    // Revoke first, then drop the user this run created, so that a retry starts clean. An incomplete cleanup is reported, never hidden.
    private static async Task Discard(InvocationConfiguration io, MetricsTokenApi api, string user, string? token)
    {
        var clean = true;
        try
        {
            if (token is not null)
            {
                await api.Revoke(token, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (DnsRecordOperator.IsOperationFailure(ex, CancellationToken.None))
        {
            clean = false;
        }

        try
        {
            await api.DeleteUser(user, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (DnsRecordOperator.IsOperationFailure(ex, CancellationToken.None))
        {
            clean = false;
        }

        await io.Error.WriteLineAsync((clean ? "The token was revoked and the user created by this run was deleted."
            : $"Cleanup incomplete: revoke the token and delete user '{user}' in the administration console.").AsMemory(), CancellationToken.None).ConfigureAwait(false);
    }

    private static async Task<string?> Prove(MetricsTokenProbe probe, string token, CancellationToken ct)
        => !await probe.ReadsMetrics(token, ct).ConfigureAwait(false) ? "The token cannot read the metrics endpoint."
            : await probe.ReachesPrivileged(token, ct).ConfigureAwait(false) ? "The token can read Settings or Administration, so its user holds more than view-only rights." : null;

    private static async Task<MetricsTokenDeclaration?> Declaration(InvocationConfiguration io, string path, CancellationToken ct)
    {
        try
        {
            return await MetricsTokenDeclaration.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException)
        {
            await io.Error.WriteLineAsync("Invalid Technitium metrics token declaration.".AsMemory(), ct).ConfigureAwait(false);
            return null;
        }
    }

    private static string RandomPassword() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
