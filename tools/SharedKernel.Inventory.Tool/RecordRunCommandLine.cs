using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes <c>metrics record-run</c>, which records what an apply lane did.</summary>
internal static class RecordRunCommandLine
{
    /// <summary>Adds the command to the <c>metrics</c> command.</summary>
    /// <param name="parent">The <c>metrics</c> command.</param>
    /// <param name="openTransport">Creates the HTTP transport, or <see langword="null"/> for the default.</param>
    /// <param name="clock">The clock, or <see langword="null"/> for the system clock.</param>
    /// <param name="operation">The operator, or <see langword="null"/> to build one from the other parameters.</param>
    public static void Add(Command parent, Func<HttpMessageHandler>? openTransport, TimeProvider? clock, RecordRunOperator? operation = null)
    {
        var controller = operation ?? new(openTransport, clock);
        var site = new SiteOption("Private versioned apply-record declaration.");
        var exit = new Option<int>("--exit-code") { Required = true, Description = "The exit code the lane ended with, 0 to 255." };
        var lane = new Option<string?>("--lane") { Description = "The lane. Without it the lane is the playbook of the command given after --." };
        var noPush = new Option<bool>("--no-push") { Description = "Write the state file only." };
        var command = new Argument<string[]>("command") { Arity = ArgumentArity.ZeroOrMore, Description = "The ansible command that was run, after --. A check run is not recorded." };
        var record = new Command("record-run", "Record when an apply lane last ran and last worked, and what it exited with. Never changes the exit code of the lane it describes.") { site, exit, lane, noPush, command };
        record.SetAction(async (args, ct) => await controller.Run(args.InvocationConfiguration, args.GetRequiredValue(site), args.GetValue(lane), args.GetValue(command) ?? [],
            args.GetRequiredValue(exit), !args.GetValue(noPush), ct).ConfigureAwait(false));
        parent.Subcommands.Add(record);
    }
}
