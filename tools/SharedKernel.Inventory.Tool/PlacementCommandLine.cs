using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds <c>placement check</c> and <c>placement advise</c>.</summary>
internal static class PlacementCommandLine
{
    /// <summary>Creates the <c>placement</c> command.</summary>
    public static Command Create()
    {
        var site = new SiteOption("Versioned declaration with the three hosts, the facts of every service and where each is declared to run.");
        var mode = new Option<string?>("--mode") { Description = "Override the declared mode for this run." };
        mode.AcceptOnlyFromAmong(PlacementModes.Names);
        var json = new Option<bool>("--json") { Description = "Write JSON instead of text." };

        var check = new Command("check", "Read-only: apply the gates to every declared service and fail each one that is declared where its facts do not put it. Exits 1 on any failure.") { site, mode, json };
        check.SetAction(async (parsed, ct) => await PlacementOperator.Check(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), parsed.GetValue(mode), parsed.GetValue(json), ct).ConfigureAwait(false));

        var service = new Option<string>("--service") { Required = true, Description = "The service to answer for." };
        var advise = new Command("advise", "Read-only: answer for one service from its facts, with the gate that decided.") { site, service, mode, json };
        advise.SetAction(async (parsed, ct) => await PlacementOperator.Advise(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), parsed.GetRequiredValue(service), parsed.GetValue(mode), parsed.GetValue(json), ct).ConfigureAwait(false));

        return new Command("placement", "Decide where each service runs, by gates in order.") { check, advise };
    }
}
