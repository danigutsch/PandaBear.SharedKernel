using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes <c>metrics agent-usage</c>, which reports the tokens each declared coding-agent harness spent.</summary>
internal static class AgentUsageCommandLine
{
    /// <summary>Adds the command to the <c>metrics</c> command.</summary>
    /// <param name="parent">The <c>metrics</c> command.</param>
    /// <param name="openTransport">Creates the HTTP transport, or <see langword="null"/> for the default.</param>
    public static void Add(Command parent, Func<HttpMessageHandler>? openTransport)
    {
        var worker = new AgentUsageOperator(openTransport);
        var site = new SiteOption("Versioned agent usage declaration.");
        var window = new Option<string>("--window") { DefaultValueFactory = _ => "7d", Description = "How far back to read, such as 12h or 7d." };
        var timeout = SmokeOptions.Timeout();
        var json = new Option<bool>("--json") { Description = "Print the normalized rows as JSON." };
        var usage = new Command("agent-usage", "Report the tokens each declared agent harness spent, by agent and model. A store that cannot be read exits 2.") { site, window, timeout, json };
        usage.SetAction(async (parsed, ct) => await worker.Report(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), parsed.GetRequiredValue(window),
            parsed.GetValue(timeout), parsed.GetValue(json), ct).ConfigureAwait(false));
        parent.Subcommands.Add(usage);
    }
}
