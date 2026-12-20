using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds <c>firmware status</c>.</summary>
internal static class FirmwareCommandLine
{
    /// <summary>Creates the <c>firmware</c> command.</summary>
    /// <param name="operation">The operator, or <see langword="null"/> to create one that reads the system clock.</param>
    public static Command Create(FirmwareOperator? operation = null)
    {
        var worker = operation ?? new();
        var site = new SiteOption("Versioned roster of every device that runs firmware.");
        var today = new Option<string?>("--today") { Description = "The date that age is counted to, as yyyy-MM-dd. Default: today by the system clock." };
        var fail = new Option<bool>("--fail-on-behind") { Description = "Exit 1 when a device is known to be behind, for a sweep and not for a gate." };
        var status = new Command("status", "Read-only: report what firmware every device runs, worst first, and which ones nobody is watching. Nothing asks a device.") { site, today, fail };
        status.SetAction(async (parsed, ct) => await worker.Status(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), parsed.GetValue(today), parsed.GetValue(fail), ct).ConfigureAwait(false));
        return new Command("firmware", "Report the firmware state of a declared roster.") { status };
    }
}
