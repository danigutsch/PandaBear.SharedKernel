using System.CommandLine;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Mints a WebDAV app token for one rostered account and delivers it to an owner-only file, never to a stream.</summary>
/// <remarks>
/// Minting always creates a new token: running it again adds another one, and nothing is replaced. The output file must not exist yet. The token goes to
/// that file only after impersonation is back off, so a run that cannot put the switch back keeps nothing.
/// </remarks>
/// <param name="host">The outside world.</param>
internal sealed class OpenCloudMintOperator(OpenCloudHost host)
{
    /// <summary>Adds the <c>mint</c> command.</summary>
    internal static void AddCommand(Command parent, OpenCloudHost host)
    {
        var controller = new OpenCloudMintOperator(host);
        var site = new Option<string>("--site") { Required = true, Description = "Private versioned OpenCloud token declaration." };
        var user = new Option<string>("--user") { Required = true, Description = "Rostered account the token is minted for." };
        var output = new Option<string>("--output") { Required = true, Description = "New owner-only file that receives the token. An existing file is never replaced." };
        var timeout = new Option<double>("--timeout") { DefaultValueFactory = _ => 30, Description = "Deadline per request in seconds." };
        var mint = new Command("mint", "Turn impersonation on for one request, create a WebDAV app token for the account, turn it off again and write the token to the output file.") { site, user, output, timeout };
        mint.SetAction((args, ct) => controller.Run(args.InvocationConfiguration, args.GetRequiredValue(site), args.GetRequiredValue(user), args.GetRequiredValue(output), args.GetValue(timeout), ct));
        parent.Subcommands.Add(mint);
    }

    private async Task<int> Run(InvocationConfiguration io, string path, string user, string output, double seconds, CancellationToken ct)
    {
        var site = await OpenCloudTokenCommand.Declaration(io, path, ct).ConfigureAwait(false);
        if (site is null)
        {
            return 1;
        }

        var deadline = OpenCloudNames.Deadline(seconds);
        if (!OpenCloudNames.IsUser(user) || !site.Roster.Contains(user, StringComparer.Ordinal) || deadline is null)
        {
            await OpenCloudHost.Refuse(io, "Supply an account from the declared roster and a positive, finite per-request timeout.", ct).ConfigureAwait(false);
            return 1;
        }

        if (string.IsNullOrWhiteSpace(output) || File.Exists(output) || Directory.Exists(output) || !Directory.Exists(Path.GetDirectoryName(Path.GetFullPath(output))))
        {
            await OpenCloudHost.Refuse(io, "Supply a new output file in an existing directory; an existing file is never replaced.", ct).ConfigureAwait(false);
            return 1;
        }

        var session = await OpenCloudTokenCommand.Open(host, io, site, deadline.Value, ct).ConfigureAwait(false);
        if (session is null)
        {
            return 1;
        }

        using (session)
        {
            var outcome = await session.Minter.Mint(session.Admin, user, site.Expiry, ct).ConfigureAwait(false);
            if (outcome.Token is null)
            {
                await OpenCloudHost.Refuse(io, $"FAIL {outcome.Failure}", ct).ConfigureAwait(false);
                return 1;
            }

            return await Deliver(io, outcome.Token, output, site, user, ct).ConfigureAwait(false);
        }
    }

    private static async Task<int> Deliver(InvocationConfiguration io, OpenCloudMinted token, string output, OpenCloudTokenSite site, string user, CancellationToken ct)
    {
        try
        {
            SecureFile.WriteAllText(output, token.Token, overwrite: false, ct);
        }
        catch (IOException)
        {
            await OpenCloudHost.Refuse(io, $"FAIL The token was minted but could not be written, so it is lost. Run 'opencloud token revoke --user {user}' to remove it and mint again.", ct).ConfigureAwait(false);
            return 1;
        }

        await OpenCloudHost.Report(io, $"OK Minted a WebDAV app token for {user} that expires in {site.Expiry}; it was written to the output file.", ct).ConfigureAwait(false);
        return 0;
    }
}
