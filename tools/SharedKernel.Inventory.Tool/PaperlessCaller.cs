using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Judges the <c>ui_settings</c> answer of the document-read token against the declared account.</summary>
internal static class PaperlessCaller
{
    /// <summary>Returns the refusal text, or <see langword="null"/> when the token belongs to the declared ordinary account and that account may view documents.</summary>
    /// <exception cref="InvalidDataException">Paperless did not report the account, its staff and superuser flags and its permissions.</exception>
    internal static string? Refusal(JsonNode? answer, string declared)
    {
        if (answer is not JsonObject { } body || body["user"] is not JsonObject user || user["username"] is not JsonValue name || !name.TryGetValue<string>(out var actual)
            || user["is_superuser"] is not JsonValue superuserFlag || !superuserFlag.TryGetValue<bool>(out var superuser)
            || user["is_staff"] is not JsonValue staffFlag || !staffFlag.TryGetValue<bool>(out var staff)
            || body["permissions"] is not JsonArray permissions)
        {
            throw new InvalidDataException("Paperless did not report the token's account.");
        }

        if (actual != declared)
        {
            return $"Refused: the Paperless token belongs to account '{actual}', but the declaration names '{declared}'. Nothing was read.";
        }

        if (superuser || staff)
        {
            return $"Refused: Paperless account '{declared}' is {(superuser ? "a superuser" : "a staff member")}, but this command only reads one document and needs an ordinary account with view_document. Nothing was read.";
        }

        return permissions.Any(static permission => permission is JsonValue value && value.TryGetValue<string>(out var text) && text == "view_document")
            ? null
            : $"Refused: Paperless account '{declared}' lacks the view_document permission this command needs. Nothing was read.";
    }
}
