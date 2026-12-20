using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Logs in to a restored OpenCloud instance and reports what it can actually serve.</summary>
/// <remarks>
/// The check runs on the host that restored the bytes. It sends only GET requests. It signs in with the private app-token file that the declaration names, for
/// an ordinary account, and never with the restored administrator password; the token is never written to a stream.
/// </remarks>
/// <param name="host">The outside world.</param>
internal sealed class OpenCloudRestoreOperator(OpenCloudHost host)
{
    /// <summary>Adds <c>restore verify</c>.</summary>
    public static void AddCommands(Command parent, OpenCloudHost host)
    {
        var controller = new OpenCloudRestoreOperator(host);
        var site = new SiteOption("Private versioned restored-instance declaration.");
        var timeout = new NumberOption<double>("--timeout", "Deadline per request in seconds.") { DefaultValueFactory = _ => 30 };
        var verify = new Command("verify", "Log in to the restored instance, require a named account, drives and the declared files with their exact content.") { site, timeout };
        verify.SetAction(async (args, ct) => await controller.Run(args.InvocationConfiguration, args.GetRequiredValue(site), args.GetValue(timeout), ct).ConfigureAwait(false));
        parent.Subcommands.Add(verify);
    }

    private async Task<int> Run(InvocationConfiguration io, string path, double seconds, CancellationToken ct)
    {
        OpenCloudRestoreSite site;
        try
        {
            site = await OpenCloudRestoreSite.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            await OpenCloudHost.Refuse(io, "Invalid OpenCloud restore declaration.", ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        if (OpenCloudNames.Deadline(seconds) is not { } deadline)
        {
            await OpenCloudHost.Refuse(io, "Supply a positive, finite per-request timeout.", ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var (credential, failure) = await Credential(site, ct).ConfigureAwait(false);
        if (credential is null)
        {
            await OpenCloudHost.Refuse(io, $"REFUSED {failure}", ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        return await Verify(io, site, credential, deadline, ct).ConfigureAwait(false);
    }

    private static async Task<(string? Credential, string? Failure)> Credential(OpenCloudRestoreSite site, CancellationToken ct)
        => await OpenCloudRestoreCredential.PrivateToken(site.AppTokenFile, ct).ConfigureAwait(false) is { } token ? (token, null) : (null, "The app token file is missing or unsafe.");

    private async Task<int> Verify(InvocationConfiguration io, OpenCloudRestoreSite site, string credential, TimeSpan deadline, CancellationToken ct)
    {
        try
        {
            using var http = new HttpClient(host.Transport()) { Timeout = Timeout.InfiniteTimeSpan };
            var graph = new OpenCloudGraph(http, site.Server, OpenCloudCredentials.Basic(site.Account, credential), deadline);
            var verdict = await new OpenCloudRestoreChecker(graph).Check(site, ct).ConfigureAwait(false);
            if (verdict.Refusal is { } refusal)
            {
                await OpenCloudHost.Refuse(io, refusal, ct).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }

            foreach (var failure in verdict.Failures)
            {
                await OpenCloudHost.Refuse(io, $"FAIL {failure}", ct).ConfigureAwait(false);
            }

            if (verdict.Failures.Count > 0)
            {
                return 1;
            }

            await OpenCloudHost.Report(io, $"ok: {site.Account} authenticated, {verdict.Drives} drive(s) served, {verdict.Verified} declared file(s) verified", ct).ConfigureAwait(false);
            return 0;
        }
        catch (Exception ex) when (OperationFailure.Is(ex, ct))
        {
            await OpenCloudHost.Refuse(io, "UNPROVEN The restored instance did not give a recognisable answer, so nothing was proven.", ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
    }
}
