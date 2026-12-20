using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Revokes every app token that an account holds, which is the offboarding step that the identity provider cannot perform.</summary>
/// <remarks>
/// An app token is validated by OpenCloud itself, so it keeps working after the account is disabled in the identity provider until it expires. The account
/// need not be on the declared roster, because this exists for people who have just left it. Every token is selected, by identifier, never by age or label.
/// </remarks>
/// <param name="host">The outside world.</param>
internal sealed class OpenCloudRevokeOperator(OpenCloudHost host)
{
    /// <summary>The lifetime of the token that the sweep signs in with, so that an interrupted sweep leaves nothing long-lived behind.</summary>
    private const string SweepExpiry = "15m";

    /// <summary>Adds the <c>revoke</c> command.</summary>
    public static void AddCommand(Command parent, OpenCloudHost host)
    {
        var controller = new OpenCloudRevokeOperator(host);
        var site = new SiteOption("Private versioned OpenCloud token declaration.");
        var user = new Option<string>("--user") { Required = true, Description = "Account to sweep. It does not have to be on the roster." };
        var timeout = new NumberOption<double>("--timeout", "Deadline per request in seconds.") { DefaultValueFactory = _ => 30 };
        var revoke = new Command("revoke", "Delete every app token the account holds and prove that none remains.") { site, user, timeout };
        revoke.SetAction(async (args, ct) => await controller.Run(args.InvocationConfiguration, args.GetRequiredValue(site), args.GetRequiredValue(user), args.GetValue(timeout), ct).ConfigureAwait(false));
        parent.Subcommands.Add(revoke);
    }

    private async Task<int> Run(InvocationConfiguration io, string path, string user, double seconds, CancellationToken ct)
    {
        var site = await OpenCloudTokenCommand.Declaration(io, path, ct).ConfigureAwait(false);
        if (site is null)
        {
            return ToolExitCodes.NoResult;
        }

        var deadline = OpenCloudNames.Deadline(seconds);
        if (!OpenCloudNames.IsUser(user) || deadline is null)
        {
            await OpenCloudHost.Refuse(io, "Supply a valid account name and a positive, finite per-request timeout.", ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var session = await OpenCloudTokenCommand.Open(host, io, site, deadline.Value, ct).ConfigureAwait(false);
        if (session is null)
        {
            return ToolExitCodes.NoResult;
        }

        using (session)
        {
            var outcome = await session.Minter.Mint(session.Admin, user, SweepExpiry, ct).ConfigureAwait(false);
            if (outcome.Token is null)
            {
                await OpenCloudHost.Refuse(io, $"FAIL {outcome.Failure}", ct).ConfigureAwait(false);
                return 1;
            }

            return await Sweep(io, session, site, outcome.Token, user, deadline.Value, ct).ConfigureAwait(false);
        }
    }

    private static async Task<int> Sweep(InvocationConfiguration io, OpenCloudTokenSession session, OpenCloudTokenSite site, OpenCloudMinted own, string user, TimeSpan timeout, CancellationToken ct)
    {
        var verdict = new OpenCloudTokenVerifier(session.Http, timeout);
        var collection = OpenCloudNames.Collection(site.Server);
        var sweep = new OpenCloudSweep(session.Api, async (header, expected, token) => await verdict.Check(collection, header, expected, token).ConfigureAwait(false));
        try
        {
            var result = await sweep.Run(own, user, ct).ConfigureAwait(false);
            foreach (var id in result.Removed)
            {
                await OpenCloudHost.Report(io, $"Revoked {id} for {user}.", ct).ConfigureAwait(false);
            }

            if (result.Failure is not null)
            {
                await OpenCloudHost.Refuse(io, $"FAIL {result.Failure}", ct).ConfigureAwait(false);
                return 1;
            }

            await OpenCloudHost.Report(io, $"OK {result.Removed.Count} token(s) revoked for {user}; the token that carried out the sweep was deleted too and no longer authenticates.", ct).ConfigureAwait(false);
            return 0;
        }
        catch (Exception ex) when (OperationFailure.Is(ex, ct))
        {
            var message = ex is InvalidDataException ? ex.Message : "OpenCloud did not give an answer.";
            await OpenCloudHost.Refuse(io, $"UNPROVEN The sweep failed ({message}) and may be INCOMPLETE; run it again.", ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
    }
}
