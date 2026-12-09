using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the versioned root that every access policy declaration shares, and the file reference to the observation next to it.</summary>
internal static class AccessDeclarationFile
{
    /// <summary>Reads a bounded declaration and checks its version and its exact top-level names.</summary>
    /// <exception cref="FormatException">The declaration is oversized, ambiguous, of another version, incomplete or has an unknown name.</exception>
    internal static async Task<JsonObject> Root(string path, string[] required, string[] optional, CancellationToken ct)
    {
        var bytes = await BoundedReader.ReadFile(path, 262_144, ct).ConfigureAwait(false) ?? throw new FormatException("The declaration is larger than 256 KiB.");
        var offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        var root = PolicyNodes.Object(PolicyNodes.FromYaml(new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset)), "The declaration");
        PolicyNodes.Exact(root, "The declaration", ["version", .. required], optional);
        return PolicyNodes.Get(root, "version") is JsonValue version && version.TryGetValue<long>(out var number) && number == 1
            ? root
            : throw new FormatException("Only version 1 is supported.");
    }

    /// <summary>Reads a file reference that is relative to the declaration and does not leave its directory.</summary>
    /// <exception cref="FormatException">The value is not a repository-relative path.</exception>
    internal static string Reference(JsonNode? node, string what)
        => PolicyNodes.Required(node, what) is var text && RepositoryPath.IsValid(text) ? text : throw new FormatException($"{what} must be a relative path with '/' separators that stays below the declaration.");

    /// <summary>Reads an optional text value, or returns <see langword="null"/> when the name is absent.</summary>
    internal static string? OptionalText(JsonObject owner, string name)
        => owner.ContainsKey(name) ? PolicyNodes.Required(PolicyNodes.Get(owner, name), name) : null;
}
