using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Registers the camera commands and routes them to the shared appliance runner.</summary>
internal static class HomeAssistantCameraCommandLine
{
    /// <summary>Builds the <c>camera</c> group with its read-only and applying verbs.</summary>
    internal static Command Create(HomeAssistantAppliance appliance)
    {
        var group = new Command("camera", "Reconcile the declared MJPEG camera configuration entry.");
        foreach (var verb in new[] { "plan", "apply", "verify" })
        {
            var site = new Option<string>("--site") { Required = true, Description = "Private versioned site declaration with the owner, camera address and credential references." };
            var command = new Command(verb, verb == "apply" ? "Create the missing camera entry and confirm it with a fresh read." : "Read the configuration entries and report whether the camera is missing.") { site };
            command.SetAction((args, ct) => appliance.Run(args.InvocationConfiguration, args.GetRequiredValue(site), static declared => declared.Camera is not null,
                "Home Assistant did not confirm the declared camera.", (context, token) => new HomeAssistantCameraReconciliation(context).Execute(verb, token), ct));
            group.Subcommands.Add(command);
        }

        return group;
    }
}
