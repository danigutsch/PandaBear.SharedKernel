using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes <c>metrics agent-usage-export</c>, which sends the usage that agent harnesses recorded in a ledger as OTLP running totals.</summary>
internal static class AgentUsageExportCommandLine
{
    /// <summary>Adds the command to the <c>metrics</c> command.</summary>
    /// <param name="parent">The <c>metrics</c> command.</param>
    /// <param name="openTransport">Creates the HTTP transport, or <see langword="null"/> for the default.</param>
    /// <param name="clock">The clock, or <see langword="null"/> for the system clock.</param>
    public static void Add(Command parent, Func<HttpMessageHandler>? openTransport, TimeProvider? clock)
    {
        var worker = new AgentUsageExportOperator(openTransport, clock);
        var site = new SiteOption("Private versioned agent usage export declaration.");
        var timeout = SmokeOptions.Timeout();
        var export = new Command("agent-usage-export", "Send the token usage that agent harnesses recorded in a ledger to one OTLP address as cumulative totals. Totals that were not accepted exit 2 and are sent again by the next run.") { site, timeout };
        export.SetAction(async (parsed, ct) => await worker.Run(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), parsed.GetValue(timeout), ct).ConfigureAwait(false));
        parent.Subcommands.Add(export);
    }
}
