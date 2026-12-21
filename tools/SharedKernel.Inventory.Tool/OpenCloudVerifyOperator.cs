using System.CommandLine;
using System.Net;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reports whether a token authenticates a WebDAV request, or, after a revoke, that it no longer does.</summary>
/// <param name="host">The outside world.</param>
internal sealed class OpenCloudVerifyOperator(OpenCloudHost host)
{
    /// <summary>Adds the <c>verify</c> command.</summary>
    public static void AddCommand(Command parent, OpenCloudHost host)
    {
        var controller = new OpenCloudVerifyOperator(host);
        var site = new SiteOption("Private versioned OpenCloud token declaration.");
        var user = new Option<string>("--user") { Required = true, Description = "Account the token belongs to." };
        var reference = new Option<string>("--token-env") { Required = true, Description = "Environment variable holding the token to check." };
        var revoked = new Option<bool>("--revoked") { Description = "Require that the token is refused, as after a revoke." };
        var timeout = new NumberOption<double>("--timeout", "Deadline per request in seconds.") { DefaultValueFactory = _ => 30 };
        var verify = new Command("verify", "Send a WebDAV request with the token and require that it authenticates, or with --revoked that it is refused.") { site, user, reference, revoked, timeout };
        verify.SetAction(async (args, ct) => await controller.Run(args.InvocationConfiguration, args.GetRequiredValue(site), args.GetRequiredValue(user), args.GetRequiredValue(reference),
            args.GetValue(revoked), args.GetValue(timeout), ct).ConfigureAwait(false));
        parent.Subcommands.Add(verify);
    }

    private async Task<int> Run(InvocationConfiguration io, string path, string user, string reference, bool revoked, double seconds, CancellationToken ct)
    {
        var site = await OpenCloudTokenCommand.Declaration(io, path, ct).ConfigureAwait(false);
        if (site is null)
        {
            return ToolExitCodes.NoResult;
        }

        var deadline = OpenCloudNames.Deadline(seconds);
        if (!OpenCloudNames.IsUser(user) || !OpenCloudNames.IsReference(reference) || deadline is null)
        {
            await OpenCloudHost.Refuse(io, "Supply a valid account name, a token environment variable name and a positive, finite per-request timeout.", ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        if (host.Secret(reference) is not { Length: > 0 } token)
        {
            await OpenCloudHost.Refuse(io, "MISSING The token environment reference is unset or empty.", ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        using var http = new HttpClient(host.Transport()) { Timeout = Timeout.InfiniteTimeSpan };
        var expected = revoked ? HttpStatusCode.Unauthorized : HttpStatusCode.MultiStatus;
        var passed = await new OpenCloudTokenVerifier(http, deadline.Value).Check(OpenCloudNames.Collection(site.Server), OpenCloudCredentials.Basic(user, token), expected, ct).ConfigureAwait(false);
        await (passed ? io.Output : io.Error).WriteLineAsync((passed
            ? revoked ? $"OK The token of {user} is refused, as a revoked token must be." : $"OK The token of {user} authenticates a WebDAV request."
            : revoked ? $"FAIL The token of {user} was not refused with 401, so it may still authenticate." : $"FAIL The token of {user} does not authenticate a WebDAV request.").AsMemory(), ct).ConfigureAwait(false);
        return passed ? 0 : 1;
    }
}
