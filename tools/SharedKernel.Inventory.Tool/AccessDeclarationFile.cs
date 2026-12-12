using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the parts that the access policy declarations share: the file reference to the observation next to a declaration, and optional text.</summary>
internal static class AccessDeclarationFile
{
    /// <summary>Reads a file reference that is relative to the declaration and does not leave its directory.</summary>
    /// <exception cref="FormatException">The value is not a repository-relative path.</exception>
    internal static string Reference(JsonNode? node, string what)
        => PolicyNodes.Required(node, what) is var text && RepositoryPath.IsValid(text) ? text : throw new FormatException($"{what} must be a relative path with '/' separators that stays below the declaration.");

    /// <summary>Reads an optional text value, or returns <see langword="null"/> when the name is absent.</summary>
    internal static string? OptionalText(JsonObject owner, string name)
        => owner.ContainsKey(name) ? PolicyNodes.Required(PolicyNodes.Get(owner, name), name) : null;
}
