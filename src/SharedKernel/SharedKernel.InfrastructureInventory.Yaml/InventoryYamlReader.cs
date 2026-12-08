using System.Text.Json.Nodes;
using SharpYaml;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads versioned infrastructure inventories.</summary>
public static class InventoryYamlReader
{
    private const int MaximumCharacters = 1_048_576;

    /// <summary>Parses and validates one site document.</summary>
    /// <param name="yaml">The site document, up to 1,048,576 UTF-16 code units.</param>
    /// <returns>The inventory or a validation error that omits supplied field values.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="yaml"/> is null.</exception>
    public static Result<Inventory> Read(string yaml)
    {
        ArgumentNullException.ThrowIfNull(yaml);
        if (yaml.Length > MaximumCharacters)
        {
            return Invalid("The inventory exceeds the document size limit.");
        }

        JsonNode root;
        try
        {
            root = YamlDocumentReader.Read(yaml);
        }
        catch (YamlException error)
        {
            return Invalid(FormattableString.Invariant($"Invalid inventory YAML at line {error.Start.Line}, column {error.Start.Column}."));
        }
        catch (FormatException)
        {
            return Invalid("The YAML contains an unsupported or ambiguous value.");
        }

        try
        {
            var inventory = InventorySchema.Read(root);
            var validation = InventoryValidator.Validate(inventory);
            if (validation.IsFailure)
            {
                return Result<Inventory>.FromError(validation.ErrorDetails);
            }

            foreach (var destination in inventory.VariableDocuments.Keys)
            {
                var document = InventoryVariableRenderer.Render(inventory, destination);
                if (document.TryGetError(out var invalid))
                {
                    return Result<Inventory>.FromError(invalid);
                }
            }

            return Result.Ok(inventory);
        }
        catch (FormatException error)
        {
            return Invalid(error.Message);
        }
    }

    private static Result<Inventory> Invalid(string message)
        => Result.Invalid<Inventory>(message, "inventory", message);
}
