using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes <c>metrics drill plan</c> and <c>metrics drill report</c>, which plan an alert drill and record what it fired.</summary>
internal static class DrillCommandLine
{
    /// <summary>Adds the command to the <c>metrics</c> command.</summary>
    /// <param name="parent">The <c>metrics</c> command.</param>
    /// <param name="openTransport">Creates the HTTP transport, or <see langword="null"/> for the default.</param>
    /// <param name="clock">The clock, or <see langword="null"/> for the system clock.</param>
    public static void Add(Command parent, Func<HttpMessageHandler>? openTransport, TimeProvider? clock)
    {
        var worker = new DrillOperator(openTransport, clock);
        var site = new SiteOption("Versioned alert drill declaration.");
        var at = new Option<string?>("--at") { Description = "Plan as if it were this local time, such as 2026-09-01T12:00." };
        var refuse = new Option<bool>("--refuse-outside-window") { Description = "Exit 1 when a stop started now cannot finish inside the window." };
        var plan = new Command("plan", "Print what the drill would do in clock times: when the source stops, when it comes back and how much of the window is left. Changes nothing.") { site, at, refuse };
        plan.SetAction(async (parsed, ct) => await worker.Plan(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), parsed.GetValue(at), parsed.GetValue(refuse), ct).ConfigureAwait(false));

        var window = new Option<string>("--window") { Required = true, Description = "How far back to read, such as 12h. It has to reach back past the start of the drill." };
        var timeout = SmokeOptions.Timeout();
        var report = new Command("report", "Read what fired in the window: whether the drilled alert reached firing, what else fired, and the notifications sent. A store that cannot be read exits 2.") { site, window, timeout };
        report.SetAction(async (parsed, ct) => await worker.Report(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), parsed.GetRequiredValue(window), parsed.GetValue(timeout), ct).ConfigureAwait(false));
        parent.Subcommands.Add(new Command("drill", "Plan an alert drill in its window and record what the drill fired.") { plan, report });
    }
}
