using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>The account commands of the in-memory appliance, applied to its user list.</summary>
internal static class FakeHomeAssistantAccounts
{
    /// <summary>Applies one command and returns its result, or null when the command is refused or unknown.</summary>
    internal static JsonNode? Apply(FakeHomeAssistant appliance, FakeHomeAssistantUser caller, string type, JsonObject request)
    {
        var target = appliance.Users.FirstOrDefault(user => user.Id == (string?)request["user_id"]);
        switch (type)
        {
            case "auth/current_user":
                return new JsonObject { ["name"] = caller.Name, ["is_owner"] = caller.IsOwner, ["is_admin"] = caller.IsOwner || caller.Groups.Contains("system-admin") };
            case "config/auth/list":
                return appliance.Listing?.DeepClone() ?? new JsonArray([.. appliance.Users.Select(Describe)]);
            case "config/auth/create":
                var created = new FakeHomeAssistantUser { Id = "user-" + (appliance.Users.Count + 1), Name = (string)request["name"]! };
                created.Groups.AddRange(request["group_ids"]!.AsArray().Select(static group => (string)group!));
                return Write(appliance, () => appliance.Users.Add(created), appliance.MalformedCreate ? new JsonObject { ["user"] = new JsonObject() } : new JsonObject { ["user"] = Describe(created) });
            case "config/auth/update" when target is { IsOwner: false }:
                return Write(appliance, () => Replace(target.Groups, request["group_ids"]!.AsArray()), new JsonObject { ["user"] = Describe(target) });
            case "config/auth/delete" when target is { IsOwner: false }:
                return Write(appliance, () => appliance.Users.Remove(target), new JsonObject());
            case "config/auth_provider/homeassistant/create" when target is not null || appliance.IgnoreWrites:
                return Write(appliance, () => (target!.Username, target.Password) = ((string)request["username"]!, (string)request["password"]!), new JsonObject());
            case "config/auth_provider/homeassistant/admin_change_password" when target is not null && caller.IsOwner:
                return Write(appliance, () => target.Password = (string)request["password"]!, new JsonObject());
            default:
                return null;
        }
    }

    private static JsonNode Write(FakeHomeAssistant appliance, Action change, JsonNode result)
    {
        if (!appliance.IgnoreWrites)
        {
            change();
        }

        return result;
    }

    private static void Replace(List<string> groups, JsonArray replacement)
    {
        groups.Clear();
        groups.AddRange(replacement.Select(static group => (string)group!));
    }

    private static JsonObject Describe(FakeHomeAssistantUser user) => new()
    {
        ["id"] = user.Id,
        ["username"] = user.Username,
        ["name"] = user.Name,
        ["is_owner"] = user.IsOwner,
        ["system_generated"] = user.IsSystem,
        ["group_ids"] = new JsonArray([.. user.Groups.Select(static group => (JsonNode)group)])
    };
}
