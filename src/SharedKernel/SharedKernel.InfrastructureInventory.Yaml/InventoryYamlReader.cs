using System.Text;
using System.Text.Json.Nodes;
using SharpYaml;
using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads versioned infrastructure inventories.</summary>
public static class InventoryYamlReader
{
    private const int MaximumCharacters = 1_048_576;

    private static readonly UTF8Encoding SiteEncoding = new(false, true);

    /// <summary>Reads up to one MiB of UTF-8 site YAML and validates its declarations.</summary>
    /// <param name="path">Path supplied by the site owner.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The inventory or a diagnostic that omits its contents.</returns>
    public static async Task<Result<Inventory>> ReadFile(string path, CancellationToken ct)
    {
        try
        {
            var bytes = await BoundedReader.ReadFile(path, MaximumCharacters, ct).ConfigureAwait(false);
            if (bytes is null)
            {
                return Result.Error<Inventory>("The site file exceeds the 1 MiB limit.");
            }

            var offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
            return Read(SiteEncoding.GetString(bytes, offset, bytes.Length - offset));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Result.Error<Inventory>("The site file cannot be read as UTF-8.");
        }
    }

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
