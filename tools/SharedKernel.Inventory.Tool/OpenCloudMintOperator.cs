using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Mints a WebDAV app token for one rostered account and delivers it to an owner-only file or a key of the site store, never to a stream.</summary>
/// <remarks>
/// Minting always creates a new token: running it again adds another one, and nothing is replaced. The output file must not exist yet. The token goes to
/// that file only after impersonation is back off, so a run that cannot put the switch back keeps nothing.
/// </remarks>
/// <param name="host">The outside world.</param>
internal sealed class OpenCloudMintOperator(OpenCloudHost host)
{
    /// <summary>Adds the <c>mint</c> command.</summary>
    public static void AddCommand(Command parent, OpenCloudHost host)
    {
        var controller = new OpenCloudMintOperator(host);
        var site = new SiteOption("Private versioned OpenCloud token declaration.");
        var user = new Option<string>("--user") { Required = true, Description = "Rostered account the token is minted for." };
        var output = MintDestination.OutputOption("token");
        var store = MintDestination.StoreOption("token");
        var timeout = new NumberOption<double>("--timeout", "Deadline per request in seconds.") { DefaultValueFactory = _ => 30 };
        var mint = new Command("mint", "Turn impersonation on for one request, create a WebDAV app token for the account, turn it off again and write the token to the output file or the store.") { site, user, output, store, timeout };
        mint.SetAction(async (args, ct) => await controller.Run(args.InvocationConfiguration, args.GetRequiredValue(site), args.GetRequiredValue(user), MintDestination.Read(args, output, store), args.GetValue(timeout), ct).ConfigureAwait(false));
        parent.Subcommands.Add(mint);
    }

    private async Task<int> Run(InvocationConfiguration io, string path, string user, MintDestination destination, double seconds, CancellationToken ct)
    {
        var site = await OpenCloudTokenCommand.Declaration(io, path, ct).ConfigureAwait(false);
        if (site is null)
        {
            return ToolExitCodes.NoResult;
        }

        var deadline = OpenCloudNames.Deadline(seconds);
        if (!OpenCloudNames.IsUser(user) || !site.Roster.Contains(user, StringComparer.Ordinal) || deadline is null)
        {
            await OpenCloudHost.Refuse(io, "Supply an account from the declared roster and a positive, finite per-request timeout.", ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var unusable = destination.Problem ?? await destination.Preflight(ct).ConfigureAwait(false);
        if (unusable is not null)
        {
            await OpenCloudHost.Refuse(io, unusable, ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var session = await OpenCloudTokenCommand.Open(host, io, site, deadline.Value, ct).ConfigureAwait(false);
        if (session is null)
        {
            return ToolExitCodes.NoResult;
        }

        using (session)
        {
            var outcome = await session.Minter.Mint(session.Admin, user, site.Expiry, ct).ConfigureAwait(false);
            if (outcome.Token is null)
            {
                await OpenCloudHost.Refuse(io, $"FAIL {outcome.Failure}", ct).ConfigureAwait(false);
                return 1;
            }

            return await Deliver(io, outcome.Token, destination, site, user, ct).ConfigureAwait(false);
        }
    }

    private static async Task<int> Deliver(InvocationConfiguration io, OpenCloudMinted token, MintDestination destination, OpenCloudTokenSite site, string user, CancellationToken ct)
    {
        try
        {
            await destination.Deliver(token.Token, ct).ConfigureAwait(false);
        }
        catch (IOException)
        {
            await OpenCloudHost.Refuse(io, $"FAIL The token was minted but could not be written, so it is lost. Run 'opencloud token revoke --user {user}' to remove it and mint again.", ct).ConfigureAwait(false);
            return 1;
        }

        await OpenCloudHost.Report(io, $"OK Minted a WebDAV app token for {user} that expires in {site.Expiry}; it was written to {destination.Where}.", ct).ConfigureAwait(false);
        return 0;
    }
}
