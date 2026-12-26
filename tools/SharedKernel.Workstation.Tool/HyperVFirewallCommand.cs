using System.CommandLine;

namespace SharedKernel.Workstation.Tool;

/// <summary>The <c>workstation hyperv-firewall</c> command.</summary>
internal static class HyperVFirewallCommand
{
    /// <summary>Creates the command.</summary>
    /// <param name="workingDirectory">The absolute directory that the root is resolved from.</param>
    /// <param name="host">The host.</param>
    public static Command Create(string workingDirectory, WorkstationHost host)
    {
        var distribution = Distribution(isRequired: true);
        return StepCommand.Create(
            new Command("hyperv-firewall", "Create the declared Hyper-V firewall rules on Windows for the current addresses of the host. apply needs an elevated terminal."),
            workingDirectory,
            [distribution],
            async (request, cancellationToken) =>
            {
                WorkstationCommandLine.RequirePlatform(host.IsWindows, "Windows");
                var step = request.Steps(host).HyperVFirewall(request.ParseResult.GetRequiredValue(distribution));
                return await StepCommand.Run(step, request, host.IsElevated, cancellationToken).ConfigureAwait(false);
            },

            // WHY: Even a plan starts the program of localAddressCommand.
            checksAccessOnWindows: true);
    }

    /// <summary>Creates the option that names the WSL distribution.</summary>
    /// <param name="isRequired">Whether a command line without it is refused.</param>
    public static Option<string> Distribution(bool isRequired)
    {
        Option<string> distribution = new("--distribution")
        {
            Description = "The WSL distribution that the Hyper-V firewall rules are for. It must be registered for the account that runs the command.",
            HelpName = "name",
            Required = isRequired,
        };
        distribution.Validators.Add(static result =>
        {
            var value = result.Tokens is [var token] ? token.Value : string.Empty;
            if (string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl))
            {
                result.AddError("--distribution must be visible text.");
            }
        });
        return distribution;
    }
}
