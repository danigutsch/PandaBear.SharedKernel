using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes the recovery heartbeat as the <c>monitoring heartbeat</c> command.</summary>
internal static class HeartbeatCommandLine
{
    /// <summary>Creates the command.</summary>
    /// <param name="operation">The operator, or <see langword="null"/> for the default one.</param>
    internal static Command Create(HeartbeatOperator? operation = null)
    {
        var controller = operation ?? new();
        var site = new Option<string>("--site") { Required = true, Description = "Private versioned heartbeat declaration." };
        var service = new Option<string>("--service") { Required = true, Description = "Service that reports; it must be listed in the declaration." };
        var result = new Option<string?>("--result") { Description = "success or failure to report a result. Without it, the controller heartbeat is pushed." };
        result.AcceptOnlyFromAmong("success", "failure");
        var heartbeat = new Command("heartbeat", "Push the recovery controller's heartbeat or result to a Gatus external endpoint. Exit 1 when delivery is not proven.") { site, service, result };
        heartbeat.SetAction((args, ct) => controller.Run(args.InvocationConfiguration, args.GetRequiredValue(site), args.GetRequiredValue(service), args.GetValue(result), ct));
        return heartbeat;
    }
}
