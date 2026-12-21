using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Registers the camera commands and routes them to the shared appliance runner.</summary>
internal static class HomeAssistantCameraCommandLine
{
    /// <summary>Builds the <c>camera</c> group with its read-only and applying verbs.</summary>
    public static Command Create(HomeAssistantAppliance appliance)
    {
        var group = new Command("camera", "Reconcile the declared MJPEG camera configuration entry.");
        DeclaredStateCommand.Add(group, "Private versioned site declaration with the owner, camera address and credential references.",
        [
            new("plan", "Read the configuration entries and report whether the camera is missing."),
            new("apply", "Create the missing camera entry and confirm it with a fresh read."),
            new("verify", "Read the configuration entries and report whether the camera is missing."),
        ], async (args, verb, site, ct) => await appliance.Run(args.InvocationConfiguration, site, static declared => declared.Camera is not null,
            "Home Assistant did not confirm the declared camera.", async (context, token) => await new HomeAssistantCameraReconciliation(context).Execute(verb, token).ConfigureAwait(false), ct).ConfigureAwait(false));

        return group;
    }
}
