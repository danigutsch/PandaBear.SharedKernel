using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the <c>images</c> commands: whether each image reference is pinned and still served, whether the recorded published images are still live, and whether the stacks satisfy the parity contract.</summary>
internal static class ImagesCommandLine
{
    /// <summary>Creates <c>images pins verify</c>, <c>images pins update</c>, <c>images published verify</c> and <c>images parity verify</c>.</summary>
    /// <param name="operation">The operator, or <see langword="null"/> for the real network.</param>
    internal static Command Create(ImagesOperator? operation = null)
    {
        var worker = operation ?? new();
        var adopt = new Option<bool>("--adopt-drift") { Description = "Also overwrite a digest that differs from what the registry serves, after an operator has looked at the drift." };
        var offline = new Option<bool>("--offline") { Description = "Judge only the pin rule and conflicts; do not ask a registry." };
        var pins = new Command("pins", "Judge the image references of the declared files, and write the digests they lack.")
        {
            Leaf(worker, "verify", "Prints OK or FAIL per reference and exits 1 when any reference is not an exact tag with a digest the registry still serves, or one image carries two digests.", ImagesAction.PinsVerify, offline, null),
            Leaf(worker, "update", "Writes the digest the registry serves for a reference that has none, keeping comments and layout. Refuses to overwrite a digest unless --adopt-drift is given.", ImagesAction.PinsUpdate, null, adopt)
        };
        return new Command("images", "Check container image pins, published images and the standby parity contract of a site. Every command but 'pins update' is read-only.")
        {
            pins,
            new Command("published", "Re-read the registry for the images that a record file says were published.") { Leaf(worker, "verify", "Prints OK or FAIL per recorded image and exits 1 when a digest drifted or a tag is gone.", ImagesAction.Published, null, null) },
            new Command("parity", "Check stacks against the standby parity contract, without contacting any host.") { Leaf(worker, "verify", "Prints OK or FAIL per stack and finding and exits 1 when any stack breaks the contract.", ImagesAction.Parity, null, null) }
        };
    }

    private static Command Leaf(ImagesOperator worker, string name, string summary, ImagesAction action, Option<bool>? offline, Option<bool>? adopt)
    {
        var site = new SiteOption("Versioned declaration with optional pins, published and parity sections.");
        var timeout = new NumberOption<double>("--timeout", "Deadline in seconds for each registry request.") { DefaultValueFactory = _ => 15 };
        var command = new Command(name, summary) { site, timeout };
        foreach (var option in new[] { offline, adopt }.OfType<Option<bool>>())
        {
            command.Options.Add(option);
        }

        command.SetAction(async (parsed, ct) =>
        {
            var seconds = parsed.GetValue(timeout);
            if (!SmokeOptions.Valid(seconds))
            {
                await parsed.InvocationConfiguration.Error.WriteLineAsync("Supply a finite per-request timeout inside the supported timer range.".AsMemory(), ct).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }

            return await worker.Run(parsed.InvocationConfiguration, new(action, parsed.GetRequiredValue(site), seconds, offline is not null && parsed.GetValue(offline), adopt is not null && parsed.GetValue(adopt)), ct).ConfigureAwait(false);
        });
        return command;
    }
}
