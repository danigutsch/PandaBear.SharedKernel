using System.CommandLine;
using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.ServiceRecovery.Tool;

/// <summary>Collects the site, selected host and service and the committed native deployment identity.</summary>
internal sealed class RecoverySelection(string prefix)
{
    private readonly Option<string> _site = Required(prefix + "site", "Versioned site YAML path.");
    private readonly Option<string> _host = Required(prefix + "host", "Site host identifier.");
    private readonly Option<string> _service = Required(prefix + "service", "The declared Forgejo service identifier.");
    private readonly Option<string> _project = Required(prefix + "project", "The stable Compose project for this site deployment.");
    private readonly Option<string> _compose = Required(prefix + "compose", "The exact reviewed Compose file.");
    private readonly Option<string> _context = new("--" + prefix + "context") { Description = "Preconfigured native Docker context for this deployment." };

    /// <summary>Adds all selectors for this deployment to the command.</summary>
    internal void Add(Command command)
    {
        foreach (var option in new[] { _site, _host, _service, _project, _compose, _context })
        {
            command.Options.Add(option);
        }
    }

    /// <summary>Reads the selected site and validates its deployment identity.</summary>
    /// <exception cref="InvalidDataException">The site failed validation.</exception>
    internal async Task<RecoveryDeployment> Read(ParseResult parsed, CancellationToken ct)
    {
        var inventory = await InventoryYamlReader.ReadFile(parsed.GetValue(_site)!, ct).ConfigureAwait(false);
        if (inventory.IsFailure)
        {
            throw new InvalidDataException("The selected site YAML did not pass validation.");
        }

        return RecoveryDeployment.Select(inventory.Value, parsed.GetValue(_host)!, parsed.GetValue(_service)!, parsed.GetValue(_project)!,
            Path.GetFullPath(parsed.GetValue(_compose)!), parsed.GetValue(_context));
    }

    private static Option<string> Required(string name, string description) => new("--" + name) { Required = true, Description = description };
}
