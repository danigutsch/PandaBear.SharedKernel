using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the <c>catalog</c> commands that render the generated pages of a site from its catalogs and hold them against drift.</summary>
internal static class CatalogCommandLine
{
    /// <summary>Creates <c>catalog portal</c>, <c>catalog clients</c> and <c>catalog interface</c>.</summary>
    internal static Command Create()
    {
        var root = new Command("catalog", "Render a page generated from a site's catalogs, or check that the committed copy is current.");
        root.Subcommands.Add(Leaf("portal", "Render the dashboard services page from the portal catalog.", GeneratorJobs.Portal));
        root.Subcommands.Add(Leaf("clients", "Render the per-platform client coverage page from the client catalog.", GeneratorJobs.Clients));
        root.Subcommands.Add(Leaf("interface", "Render the machine-readable interface: domain, resolvers and endpoints with their gates.", GeneratorJobs.Interface));
        return root;
    }

    private static Command Leaf(string name, string description, Func<GeneratorSite, CancellationToken, Task<GeneratedFile>> build)
    {
        var site = new Option<string>("--site") { Required = true, Description = "Private versioned declaration with the section of this page." };
        var check = new Option<bool>("--check") { Description = "Exit 1 when the committed page differs from a fresh render. Writes nothing." };
        var command = new Command(name, description) { site, check };
        command.SetAction((parsed, ct) => GeneratorOperator.Run(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), parsed.GetValue(check), declared => build(declared, ct), ct));
        return command;
    }
}
