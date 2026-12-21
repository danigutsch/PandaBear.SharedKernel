using System.CommandLine;
using System.Text.RegularExpressions;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Validates the configuration staged by a site's delivery pipeline and its separate HTTP store settings.</summary>
internal static partial class HomeAssistantCommandLine
{
    /// <summary>Builds the Home Assistant validator command.</summary>
    public static Command Create(HomeAssistantPodman? podman = null, HomeAssistantAppliance? appliance = null)
    {
        var image = new Option<string>("--image") { Required = true, Description = "Locally available Home Assistant image pinned by registry digest." };
        var file = new Option<string>("--configuration") { Required = true, Description = "Staged appliance configuration.yaml file." };
        var http = new Option<string>("--http-settings") { Required = true, Description = "JSON object supplied to the Home Assistant HTTP storage schema." };
        var rejection = new Option<bool>("--expect-rejection") { Description = "Require native schema rejections for both deliberately invalid site fixtures." };
        var validate = new Command("validate", "Run both native validators in separate local containers without networking.") { image, file, http, rejection };
        validate.SetAction(async (p, ct) => await Run(p.InvocationConfiguration, p.GetRequiredValue(image), p.GetRequiredValue(file), p.GetRequiredValue(http),
            p.GetValue(rejection), podman, ct).ConfigureAwait(false));
        var root = new Command("home-assistant", "Validate configuration and reconcile the declared Home Assistant owner, location, accounts, camera, configuration delivery, backup target and restore drill.") { validate };
        HomeAssistantOnboarding.AddCommands(root);
        var native = appliance ?? new HomeAssistantAppliance();
        root.Subcommands.Add(HomeAssistantAccountsCommandLine.Create(native));
        root.Subcommands.Add(HomeAssistantCameraCommandLine.Create(native));
        root.Subcommands.Add(HomeAssistantConfigCommandLine.Create(native));
        root.Subcommands.Add(HomeAssistantBackupTargetCommandLine.Create(native));
        root.Subcommands.Add(HomeAssistantRestoreCommandLine.Create(native));
        return root;
    }

    private static async Task<int> Run(InvocationConfiguration io, string image, string file, string http, bool rejection, HomeAssistantPodman? podman, CancellationToken ct)
    {
        if (image.Length > 512 || !DigestReference().IsMatch(image))
        {
            await io.Error.WriteLineAsync("Supply a registry image reference pinned to a SHA-256 digest.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        try
        {
            var configuration = await BoundedReader.ReadFile(file, 1024 * 1024, ct).ConfigureAwait(false);
            var settings = await BoundedReader.ReadFile(http, 128 * 1024, ct).ConfigureAwait(false);
            if (configuration is not { Length: > 0 } || settings is not { Length: > 0 })
            {
                await io.Error.WriteLineAsync("The staged configuration or HTTP settings are empty or exceed the input limit.".AsMemory(), ct).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }

            var engine = podman ?? new HomeAssistantPodman(PathExecutableResolver.Default.Resolve("podman"));
            return await HomeAssistantValidation.Run(io, engine, image, configuration, settings, rejection, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or TimeoutException)
        {
            await io.Error.WriteLineAsync("The site inputs or the local Podman validator could not be used.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
    }

    // Accept a registry with an optional port, a repository path, an optional tag and exactly one immutable digest.
    [GeneratedRegex(@"\A[a-z0-9][a-z0-9.\-]*(?::[0-9]+)?(?:/[a-z0-9][a-z0-9._\-]*)+(?::[a-zA-Z0-9_][a-zA-Z0-9_.\-]*)?@sha256:[a-f0-9]{64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex DigestReference();
}
