using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>One blueprint instance as Authentik lists it.</summary>
/// <param name="Id">The instance identifier, which is a GUID and so is safe to place in a request path.</param>
/// <param name="Path">The blueprint path that the instance was imported from.</param>
/// <param name="Status">The import status that Authentik reports, or <c>unknown</c>.</param>
internal sealed record AuthentikBlueprint(string Id, string Path, string Status)
{
    /// <summary>The status that a blueprint import ends in when every entry landed.</summary>
    internal const string Successful = "successful";

    /// <summary>Gets a value indicating whether the last import ended successfully.</summary>
    internal bool IsSuccessful => Status == Successful;

    /// <summary>Gets the status in a form that is safe to print, because the server chooses its text.</summary>
    internal string PrintableStatus => Status.Length is > 0 and <= 32 && Status.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? Status : "unrecognized";

    /// <summary>Reads an instance from a listing or a detail response.</summary>
    /// <exception cref="InvalidDataException">The instance has no GUID identifier or no path.</exception>
    internal static AuthentikBlueprint From(JsonObject node)
    {
        var id = AuthentikApi.Text(node, "pk");
        var path = AuthentikApi.Text(node, "path");
        return id is not null && Guid.TryParseExact(id, "D", out _) && path is not null
            ? new(id, path, AuthentikApi.Text(node, "status") ?? "unknown")
            : throw new InvalidDataException("The Authentik blueprint instance was not in the documented shape.");
    }
}
