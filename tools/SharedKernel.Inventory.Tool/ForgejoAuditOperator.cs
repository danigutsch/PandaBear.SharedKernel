using System.CommandLine;
using SharedKernel.CommandLine;
using System.Globalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Audits the declared repositories for merges that landed before their required checks were green. The audit only reads. It exits 1 when a merge
/// that no <c>knownOverrides</c> entry explains is found; an explained merge is reported and does not fail it.
/// </summary>
internal sealed class ForgejoAuditOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    private readonly ForgejoSession session = new(openTransport, readSecret);

    /// <summary>Registers <c>audit</c> under <paramref name="parent"/>.</summary>
    public static void AddCommand(Command parent, ForgejoAuditOperator? operation = null)
    {
        var worker = operation ?? new();
        var site = new SiteOption("Private versioned Forgejo declaration with a protection section and an API token reference.");
        var command = new Command("audit", "Read recent merges and exit 1 when one landed before its required checks were green and is not a declared known override.") { site };
        command.SetAction(async (args, ct) => await worker.session.Run(args.InvocationConfiguration, args.GetRequiredValue(site), ("protection", static declared => declared.Rules is not null, static _ => ForgejoRole.Owner),
            async (api, declared, token) => await Execute(args.InvocationConfiguration.Output, api, declared, token).ConfigureAwait(false), ct).ConfigureAwait(false));
        parent.Subcommands.Add(command);
    }

    private static async Task<int> Execute(TextWriter output, ForgejoApi api, ForgejoSite site, CancellationToken ct)
    {
        var unexplained = new List<ForgejoMergeOverride>();
        foreach (var rule in site.Rules!)
        {
            var audit = await ForgejoOverrideAudit.Run(api, rule, site.KnownOverrides, ct).ConfigureAwait(false);
            await audit.Report(output, ct).ConfigureAwait(false);
            unexplained.AddRange(audit.Unexplained);
        }

        await output.WriteLineAsync((unexplained.Count == 0
            ? "Audit passed."
            : $"Audit failed: {unexplained.Count.ToString(CultureInfo.InvariantCulture)} pull request(s) merged before their required checks were green. Nothing can stop a site administrator doing that and Forgejo keeps no audit log, so it is recorded here. Explain each one under knownOverrides, or treat it as the incident it is.").AsMemory(), ct).ConfigureAwait(false);
        return unexplained.Count == 0 ? 0 : 1;
    }
}
