using System.Net;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Prints a bind address only when it is one, so that a path or a variable that leads to something else never puts that value in a transcript.</summary>
internal static class AddressText
{
    private const string Hidden = "<not an address>";

    /// <summary>Returns the text when it is an IP address, <c>*</c> or <c>localhost</c>, with an optional port; otherwise a placeholder.</summary>
    internal static string Of(string text) => IsAddress(text.Trim()) ? text.Trim() : Hidden;

    /// <summary>Returns a list of addresses as <c>[a, b]</c>, or a placeholder when the node is not a list of addresses.</summary>
    internal static string List(JsonNode? node)
        => node is JsonArray items && items.All(item => PolicyNodes.Text(item) is { } text && IsAddress(text.Trim()))
            ? "[" + string.Join(", ", items.Select(item => item!.GetValue<string>().Trim())) + "]"
            : "<not a list of addresses>";

    private static bool IsAddress(string text)
    {
        if (text.Length is 0 or > 80)
        {
            return false;
        }

        if (text.StartsWith('[', StringComparison.Ordinal))
        {
            var close = text.IndexOf(']', StringComparison.Ordinal);
            return close > 1 && IsHost(text[1..close]) && (close == text.Length - 1 || Port(text[(close + 1)..]));
        }

        if (IsHost(text))
        {
            return true;
        }

        var colon = text.LastIndexOf(':', StringComparison.Ordinal);
        return colon >= 0 && text.IndexOf(':', StringComparison.Ordinal) == colon && (colon == 0 || IsHost(text[..colon])) && Port(text[colon..]);
    }

    private static bool Port(string text) => text.Length is > 1 and <= 6 && text[0] == ':' && text[1..].All(char.IsAsciiDigit);

    private static bool IsHost(string host)
        => host is "*" or "localhost"
            || (IPAddress.TryParse(host, out _) && (host.Contains(':', StringComparison.Ordinal) || host.Count(character => character == '.') == 3));
}
