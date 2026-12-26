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
        Option<string> distribution = new("--distribution")
        {
            Description = "The WSL distribution that the rules are for. It must be registered for the account that runs the command.",
            HelpName = "name",
            Required = true,
        };
        distribution.Validators.Add(static result =>
        {
            var value = result.Tokens is [var token] ? token.Value : string.Empty;
            if (string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl))
            {
                result.AddError("--distribution must be visible text.");
            }
        });
        return StepCommand.Create(
            new Command("hyperv-firewall", "Create the declared Hyper-V firewall rules on Windows for the current addresses of the host. apply needs an elevated terminal."),
            workingDirectory,
            [distribution],
            async (request, cancellationToken) =>
            {
                WorkstationCommandLine.RequirePlatform(host.IsWindows, "Windows");
                var step = CreateStep(request, request.ParseResult.GetRequiredValue(distribution), host);
                return await StepCommand.Run(step, request, host.IsElevated, cancellationToken).ConfigureAwait(false);
            },

            // WHY: Even a plan starts the program of localAddressCommand.
            checksAccessOnWindows: true);
    }

    private static HyperVFirewallStep CreateStep(StepRequest request, string distribution, WorkstationHost host)
    {
        var declaration = WorkstationCommandLine.Required(request.Configuration.HyperVFirewall, "hyperVFirewall");
        return host.AssignedAddresses is { } assigned
            ? new HyperVFirewallStep(declaration, distribution, host.Observer) { AssignedAddresses = assigned }
            : new HyperVFirewallStep(declaration, distribution, host.Observer);
    }
}
