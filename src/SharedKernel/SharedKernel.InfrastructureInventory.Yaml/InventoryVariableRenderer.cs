using SharpYaml;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Projects inventory references into a private Ansible group variable or chezmoi data document.</summary>
public static class InventoryVariableRenderer
{
    /// <summary>Renders one named YAML mapping. Native scalar styles and consumer template expressions are preserved.</summary>
    /// <param name="inventory">The validated site inventory.</param>
    /// <param name="destination">The declared consumer-relative document name.</param>
    /// <returns>The YAML document or a validation error without input values.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static Result<string> Render(Inventory inventory, string destination)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(destination);
        if (!IsVariableFile(inventory, destination) || !inventory.VariableDocuments.TryGetValue(destination, out var template))
        {
            return Invalid("Select a declared group_vars or .chezmoidata YAML document.");
        }

        try
        {
            return Result.Ok(VariableDocument.Render(inventory, template));
        }
        catch (YamlException exception)
        {
            return Invalid(FormattableString.Invariant($"Invalid variable document at line {exception.Start.Line}, column {exception.Start.Column}."));
        }
        catch (FormatException exception)
        {
            return Invalid(exception.Message);
        }
    }

    private static bool IsVariableFile(Inventory inventory, string path)
    {
        var segments = path.Split('/');
        var file = segments[^1];
        var extension = Path.GetExtension(file);
        if (extension is not (".yaml" or ".yml") || file[0] == '.' || file.Contains(".sops.", StringComparison.Ordinal)
            || !file.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
        {
            return false;
        }

        if (segments is [".chezmoidata", _])
        {
            return true;
        }

        if (segments.Length is not (2 or 3) || segments[0] != "group_vars")
        {
            return false;
        }

        var role = segments.Length == 3 ? segments[1] : Path.GetFileNameWithoutExtension(file);
        return (role == "all" || inventory.Roles.Any(item => item.Id == role)) && role.Length > 0
            && role.All(static c => char.IsAsciiLetterOrDigit(c) || c == '_');
    }

    private static Result<string> Invalid(string message) => Result.Invalid<string>(message, "variableDocuments", message);
}
