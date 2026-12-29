using System.Text.Json;

namespace SharedKernel.Backups.Restic;

/// <summary>Reads the members of a restored JSON file.</summary>
internal static class RestoredJson
{
    /// <summary>Returns the members of an object that a segment names, or the elements of an array.</summary>
    public static IEnumerable<JsonElement> Children(JsonElement element, string segment) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().Where(member => segment == RestoredMember.Any || member.NameEquals(segment)).Select(static member => member.Value),
        JsonValueKind.Array when segment == RestoredMember.Any => element.EnumerateArray(),
        _ => [],
    };

    /// <summary>Returns the value of an element.</summary>
    /// <exception cref="InvalidOperationException">The element is a text that is no Unicode.</exception>
    public static RestoredValue Value(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString() is var text ? new RestoredValue(!string.IsNullOrWhiteSpace(text), text) : default,
        JsonValueKind.Object => new RestoredValue(element.EnumerateObject().Any(), null),
        JsonValueKind.Array => new RestoredValue(element.GetArrayLength() > 0, null),
        JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => new RestoredValue(true, null),
        _ => default,
    };
}
