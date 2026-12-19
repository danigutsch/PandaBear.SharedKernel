using System.Globalization;
using System.Text.Json;

namespace SharedKernel.AI.Models;

/// <summary>Reads JSON that a provider wrote, where every part can be missing or have another type.</summary>
internal static class JsonReading
{
    // The end of the year 9999.
    private const long LastSecond = 253_402_300_799;

    /// <summary>Gets a property, or an undefined element when there is none.</summary>
    internal static JsonElement Get(this JsonElement element, string name)
        => element.ValueKind is JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

    /// <summary>Gets a text, or <see langword="null"/> when there is none.</summary>
    internal static string? Text(this JsonElement element, string name)
        => element.Get(name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    /// <summary>Gets a text that the format requires.</summary>
    /// <exception cref="ModelRequestException">The text is missing.</exception>
    internal static string RequiredText(this JsonElement element, string name)
        => element.Text(name) ?? throw Invalid();

    /// <summary>Gets a whole number, or <see langword="null"/> when there is none.</summary>
    internal static long? Number(this JsonElement element, string name)
        => element.Get(name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt64(out var number) ? number : null;

    /// <summary>Gets a time in seconds, or <see langword="null"/> when there is none that makes sense.</summary>
    internal static DateTimeOffset? Time(this JsonElement element, string name)
        => element.Number(name) is >= 0 and <= LastSecond and var seconds ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;

    /// <summary>Tells whether an element is this text.</summary>
    internal static bool Is(this JsonElement element, string text) => element.ValueKind is JsonValueKind.String && element.ValueEquals(text);

    /// <summary>Gets an amount that is a number or a text, or <see langword="null"/> when there is none.</summary>
    internal static decimal? Amount(this JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Number when element.TryGetDecimal(out var number) => number,
        JsonValueKind.String when decimal.TryParse(element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) => number,
        _ => null,
    };

    /// <summary>Gets the items of a list, or nothing when there is no list.</summary>
    internal static IEnumerable<JsonElement> Items(this JsonElement element, string name)
        => element.Get(name) is { ValueKind: JsonValueKind.Array } value ? value.EnumerateArray() : [];

    /// <summary>Gets the items of a list that the format requires.</summary>
    /// <exception cref="ModelRequestException">The list is missing.</exception>
    internal static IEnumerable<JsonElement> RequiredItems(this JsonElement element, string name)
        => element.Get(name) is { ValueKind: JsonValueKind.Array } value ? value.EnumerateArray() : throw Invalid();

    /// <summary>Reads something. Text with half a character or bytes that are no text cannot be read, which only shows when it is tried.</summary>
    /// <exception cref="ModelRequestException">A text cannot be read.</exception>
    internal static T Guard<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (InvalidOperationException)
        {
            throw Invalid();
        }
    }

    /// <summary>Creates the failure for an answer that does not follow the format.</summary>
    internal static ModelRequestException Invalid()
        => new("The provider gave an answer that does not follow its format.") { Problem = ModelProblem.InvalidAnswer };
}
