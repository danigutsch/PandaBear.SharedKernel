using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;
using Result = SharedKernel.Results.Result;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes explicit planning, application and independent verification of a reviewed host artifact.</summary>
internal static class ServiceCommandLine
{
    /// <summary>Creates the service deployment command group.</summary>
    internal static Command Create(IExecutableResolver? executables = null, IProcessRunner? controller = null)
    {
        var site = new SiteOption("Versioned site YAML.");
        var host = new Option<string>("--host") { Required = true, Description = "Selected managed host." };
        var artifact = new Option<string>("--compose-file") { Required = true, Description = "Reviewed Compose file relative to the site directory." };
        var digest = new Option<string>("--sha256") { Required = true, Description = "Approved SHA-256 of the entire Compose file." };
        var identity = new Option<string>("--age-identity") { Required = true, Description = "Local age identity file for the approved SOPS credentials." };
        var plan = new Command("plan", "List deployment and readiness differences.") { site, host, artifact, digest };
        var apply = new Command("apply", "Deploy the reviewed artifact and verify the resulting service state.") { site, host, artifact, digest, identity };
        var verify = new Command("verify", "Read the Docker state and every declared service on the selected host.") { site, host, artifact, digest };
        var command = new Command("services", "Deploy site-declared services over pinned SSH.") { plan, apply, verify };
        foreach (var verb in command.Subcommands)
        {
            verb.SetAction(async (parsed, token) =>
            {
                try
                {
                    var opened = await ManagedHost.Open(parsed.GetRequiredValue(site), parsed.GetRequiredValue(host), token, executables, controller).ConfigureAwait(false);
                    if (opened.TryGetError(out var invalid))
                    {
                        return InventoryCommandLine.Report(parsed.InvocationConfiguration.Error, invalid);
                    }

                    using var target = opened.Value;
                    var approved = await ServiceInputs.Read(target.Site, target.Host.Id, target.SiteRoot, parsed.GetRequiredValue(artifact), parsed.GetRequiredValue(digest), token).ConfigureAwait(false);
                    if (approved.TryGetError(out var unapproved))
                    {
                        return InventoryCommandLine.Report(parsed.InvocationConfiguration.Error, unapproved);
                    }

                    using var inputs = approved.Value;
                    var result = await ServiceDeployment.Run(target, inputs, verb.Name, verb == apply ? parsed.GetRequiredValue(identity) : null, parsed.InvocationConfiguration.Output, token).ConfigureAwait(false);
                    return result.TryGetError(out var error) ? InventoryCommandLine.Report(parsed.InvocationConfiguration.Error, error) : 0;
                }
                catch (Exception exception) when (exception is IOException or TimeoutException or InvalidOperationException or UnauthorizedAccessException)
                {
                    return InventoryCommandLine.Report(parsed.InvocationConfiguration.Error, Result.Error("The pinned service operation could not complete its bounded native I/O.").ErrorDetails!);
                }
            });
        }

        return command;
    }
}
