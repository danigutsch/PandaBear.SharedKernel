using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the primitive members of a pool plan document, refusing every member that is not exactly as documented.</summary>
internal static class PoolPlanFields
{
    /// <summary>Requires an object with every required name and no unknown name.</summary>
    /// <exception cref="FormatException">The node is not such an object.</exception>
    internal static JsonObject Record(JsonNode? node, string what, string[] required, string[] optional)
    {
        var record = PolicyNodes.Object(node, what);
        PolicyNodes.Exact(record, what, required, optional);
        return record;
    }

    /// <summary>Requires a list.</summary>
    /// <exception cref="FormatException">The member is not a list.</exception>
    internal static JsonArray List(JsonObject owner, string name, string what) => PolicyNodes.Array(PolicyNodes.Get(owner, name), $"{what} '{name}'");

    /// <summary>Requires a text member with content.</summary>
    /// <exception cref="FormatException">The member is missing, not text or blank.</exception>
    internal static string Text(JsonObject owner, string name, string what) => PolicyNodes.Required(PolicyNodes.Get(owner, name), $"{what} '{name}'");

    /// <summary>Reads a text member that may be absent or null.</summary>
    /// <exception cref="FormatException">The member is present and not text with content.</exception>
    internal static string? OptionalText(JsonObject owner, string name, string what) => PolicyNodes.Get(owner, name) is null ? null : Text(owner, name, what);

    /// <summary>Requires true or false.</summary>
    /// <exception cref="FormatException">The member is not a boolean.</exception>
    internal static bool Flag(JsonObject owner, string name, string what) => PolicyNodes.Kind(PolicyNodes.Get(owner, name)) switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw new FormatException($"{what} '{name}' must be true or false.")
    };

    /// <summary>Reads an unsigned decimal GUID given as a number or as text, or null when absent.</summary>
    /// <exception cref="FormatException">The member is present and not an unsigned decimal integer.</exception>
    internal static string? Guid(JsonObject owner, string name, string what)
    {
        var node = PolicyNodes.Get(owner, name);
        if (node is null)
        {
            return null;
        }

        var text = PolicyNodes.Kind(node) == JsonValueKind.Number ? node.ToJsonString() : PolicyNodes.Text(node);
        return ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value.ToString(CultureInfo.InvariantCulture)
            : throw new FormatException($"{what} '{name}' must be an unsigned decimal integer.");
    }

    /// <summary>Requires a GUID.</summary>
    /// <exception cref="FormatException">The member is missing or not an unsigned decimal integer.</exception>
    internal static string RequiredGuid(JsonObject owner, string name, string what)
        => Guid(owner, name, what) ?? throw new FormatException($"{what} '{name}' must be an unsigned decimal integer.");

    /// <summary>Reads a whole-disk device name, with or without the <c>/dev/</c> prefix.</summary>
    /// <exception cref="FormatException">The text is not a single path segment.</exception>
    internal static string Device(string name, string what)
    {
        var device = name.StartsWith("/dev/", StringComparison.Ordinal) ? name[5..] : name;
        return device.Length == 0 || device.Contains('/', StringComparison.Ordinal) || device is "." or ".." || device.Trim() != device
            ? throw new FormatException($"{what} has an invalid device name.") : device;
    }

    /// <summary>Reads a list of device names, requires at least one and refuses a repeated device.</summary>
    /// <exception cref="FormatException">The list is empty, malformed or repeats a device.</exception>
    internal static string[] Devices(JsonObject owner, string name, string what)
    {
        var devices = List(owner, name, what).Select(item => Device(PolicyNodes.Required(item, $"{what} '{name}' entry"), what)).ToArray();
        return devices.Length > 0 && devices.Distinct(StringComparer.Ordinal).Count() == devices.Length
            ? devices : throw new FormatException($"{what} '{name}' must list each device once.");
    }
}
