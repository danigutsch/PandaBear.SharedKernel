using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the read-only commands that prove a site's ntfy devices from a private declaration.</summary>
internal static class NtfyCommandLine
{
    /// <summary>Creates <c>ntfy devices verify</c>.</summary>
    internal static Command Create(NtfyDeviceOperator? operation = null)
    {
        var worker = operation ?? new();
        var site = new SiteOption("Private versioned ntfy declaration with servers, devices and an optional drill reader.");
        var timeout = new NumberOption<double>("--timeout", "Deadline in seconds for each request.") { DefaultValueFactory = _ => 15 };
        var verify = new Command("verify", "Prove each device is its own read-only user on each declared server and that anonymous visitors are refused. Sends only GET requests; exits 1 on drift and 2 when something could not be proven.") { site, timeout };
        verify.SetAction(async (parsed, ct) =>
        {
            var seconds = parsed.GetValue(timeout);
            if (!double.IsFinite(seconds) || seconds <= 0 || seconds > (uint.MaxValue - 1L) / 1000d)
            {
                await parsed.InvocationConfiguration.Error.WriteLineAsync("Supply a finite per-request timeout inside the supported timer range.".AsMemory(), ct).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }

            return await worker.Verify(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), seconds, ct).ConfigureAwait(false);
        });
        var devices = new Command("devices", "Check the devices that each have their own ntfy user.") { verify };
        return new Command("ntfy", "Check a site's ntfy servers without publishing.") { devices, NtfyRestoreCommandLine.Create() };
    }
}
