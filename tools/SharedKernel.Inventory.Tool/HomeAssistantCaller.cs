using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Judges the <c>auth/current_user</c> answer against the declared account and the role of the command.</summary>
internal static class HomeAssistantCaller
{
    /// <summary>Returns the refusal text, or <see langword="null"/> when the signed-in account is the declared one and has exactly the privilege the role requires.</summary>
    /// <exception cref="InvalidDataException">Home Assistant did not report a display name, an owner flag and an administrator flag.</exception>
    internal static string? Refusal(JsonNode? user, HomeAssistantLogin declared, HomeAssistantRole role)
    {
        if (user is not JsonObject fields || fields["name"] is not JsonValue name || !name.TryGetValue<string>(out var actual)
            || fields["is_owner"] is not JsonValue owner || !owner.TryGetValue<bool>(out var isOwner)
            || fields["is_admin"] is not JsonValue admin || !admin.TryGetValue<bool>(out var isAdmin))
        {
            throw new InvalidDataException("Home Assistant did not report the signed-in account.");
        }

        if (actual != declared.Name)
        {
            return $"Refused: the Home Assistant token for account '{declared.Username}' belongs to a user named '{actual}', but the declaration names '{declared.Name}'. Nothing was changed.";
        }

        return role switch
        {
            HomeAssistantRole.Owner when !isOwner => $"Refused: Home Assistant account '{declared.Username}' is not the owner, but this command resets passwords, which only the owner may do. Nothing was changed.",
            HomeAssistantRole.Administrator when isOwner => $"Refused: Home Assistant account '{declared.Username}' is the owner, but this command needs only an administrator. Declare a separate administrator. Nothing was changed.",
            HomeAssistantRole.Administrator when !isAdmin => $"Refused: Home Assistant account '{declared.Username}' is not an administrator, which this command needs. Nothing was changed.",
            HomeAssistantRole.Reader when isOwner || isAdmin => $"Refused: Home Assistant account '{declared.Username}' is {(isOwner ? "the owner" : "an administrator")}, but this command only reads and needs an ordinary account. Nothing was changed.",
            _ => null
        };
    }
}
