using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Small readers for members of Jellyfin documents.</summary>
internal static class JellyfinJson
{
    /// <summary>Returns whether <paramref name="node"/> is an object whose member <paramref name="name"/> is the boolean <see langword="true"/>.</summary>
    /// <param name="node">The object, or <see langword="null"/>.</param>
    /// <param name="name">The member name.</param>
    internal static bool IsTrue(this JsonNode? node, string name) => node is JsonObject policy && policy[name] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;
}
