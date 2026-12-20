using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Registers the configuration commands and routes them to the shared appliance runner.</summary>
internal static class HomeAssistantConfigCommandLine
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(15);

    /// <summary>Builds the <c>config</c> group: an offline staging verb, the appliance's own check and the verbs that reconcile its HTTP settings.</summary>
    public static Command Create(HomeAssistantAppliance appliance)
    {
        var group = new Command("config", "Stage, check and deliver the declared configuration files and HTTP settings.") { Stage(appliance), Check(appliance) };
        var supplied = new Option<string>("--appliance-configuration") { Description = "A copy of the appliance's configuration.yaml. Without it the file is neither compared nor required." };
        var restart = new Option<bool>("--restart") { Description = "Restart even when the HTTP settings are in step, because the configuration file was delivered another way." };
        DeclaredStateCommand.Add(group, SiteDescription,
        [
            new("plan", "Read the appliance and report drift without changing anything."),
            new("apply", "Check, stage the HTTP settings, restart if needed, confirm the trial and read everything again."),
            new("verify", "Read the appliance and report drift without changing anything."),
        ], async (args, verb, site, ct) => await appliance.Run(args.InvocationConfiguration, site, static declared => declared.Configuration is not null,
            "Home Assistant did not confirm the declared configuration.",
            async (context, token) => await new HomeAssistantConfigReconciliation(context).Execute(verb, args.GetValue(supplied), args.GetValue(restart), token).ConfigureAwait(false), ct, Limit).ConfigureAwait(false),
            (verb, command) =>
            {
                command.Options.Add(supplied);
                if (verb == "apply")
                {
                    command.Options.Add(restart);
                }
            });

        return group;
    }

    private static Command Stage(HomeAssistantAppliance appliance)
    {
        var site = new SiteOption(SiteDescription);
        var current = new Option<string>("--current") { Description = "The appliance's configuration.yaml. Without it the stock file of a fresh appliance is staged." };
        var output = new Option<string>("--output") { Required = true, Description = "Where to write the staged configuration.yaml." };
        var http = new Option<string>("--http-settings-output") { Required = true, Description = "Where to write the HTTP settings object." };
        var selftest = new Option<bool>("--selftest") { Description = "Stage two deliberately invalid inputs instead, for validate --expect-rejection." };
        var command = new Command("stage", "Merge the declared files into configuration.yaml for the native validators. Reads files and writes files only.") { site, current, output, http, selftest };
        command.SetAction(async (args, ct) => await appliance.Run(args.InvocationConfiguration, args.GetRequiredValue(site), static declared => declared.Configuration is not null,
            "Home Assistant configuration could not be staged.",
            async (context, token) => await new HomeAssistantConfigStaging(context).Execute(args.GetValue(current), args.GetRequiredValue(output), args.GetRequiredValue(http), args.GetValue(selftest), token).ConfigureAwait(false), ct).ConfigureAwait(false));
        return command;
    }

    private static Command Check(HomeAssistantAppliance appliance)
    {
        var site = new SiteOption(SiteDescription);
        var command = new Command("check", "Ask the appliance to validate the configuration it holds. Changes nothing.") { site };
        command.SetAction(async (args, ct) => await appliance.Run(args.InvocationConfiguration, args.GetRequiredValue(site), static declared => declared.Configuration is not null,
            "Home Assistant did not answer the configuration check.", async (context, token) => await new HomeAssistantConfigReconciliation(context).Check(token).ConfigureAwait(false), ct).ConfigureAwait(false));
        return command;
    }

    private const string SiteDescription = "Private versioned site declaration with the owner, credential reference and configuration section.";
}
