using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the read-only <c>endpoints</c> commands.</summary>
internal static class EndpointsCommandLine
{
    /// <summary>Creates <c>endpoints certificates verify</c>, <c>endpoints listeners verify</c> and <c>endpoints links verify</c>.</summary>
    /// <param name="operation">The operator, or <see langword="null"/> for the real network.</param>
    internal static Command Create(EndpointsOperator? operation = null)
    {
        var worker = operation ?? new();
        var root = new Command("endpoints", "Verify, from where the tool runs, the certificates, listeners and links that a site declares. Every command is read-only.");
        foreach (var (name, summary) in new[]
        {
            ("certificates", "Prove each endpoint's certificate: days left, the declared name, the declared chain, and the renewer's log."),
            ("listeners", "Prove which ports answer and which refuse, and judge a declared census of listening sockets."),
            ("links", "Prove that each link, and every redirect hop of it, stays on a DNS name inside the lab domain.")
        })
        {
            root.Subcommands.Add(Group(worker, name, summary));
        }

        return root;
    }

    private static Command Group(EndpointsOperator worker, string kind, string summary)
    {
        var site = new SiteOption("Versioned declaration with optional certificates, listeners and links sections.");
        var timeout = SmokeOptions.Timeout();
        var verify = new Command("verify", "Prints OK or FAIL per check and exits 1 when a check failed and 2 when one could not be proven.") { site, timeout };
        verify.SetAction(async (parsed, ct) =>
        {
            var seconds = parsed.GetValue(timeout);
            if (!SmokeOptions.Valid(seconds))
            {
                await parsed.InvocationConfiguration.Error.WriteLineAsync("Supply a finite per-request timeout inside the supported timer range.".AsMemory(), ct).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }

            return await worker.Run(parsed.InvocationConfiguration, kind, parsed.GetRequiredValue(site), seconds, ct).ConfigureAwait(false);
        });
        return new Command(kind, summary) { verify };
    }
}
