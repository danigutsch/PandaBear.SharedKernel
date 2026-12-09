using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Navigates the synthetic declarations and observations so that a test can change one value.</summary>
internal static class AccessPolicyEdits
{
    /// <summary>Returns a policy entry of a declaration.</summary>
    internal static JsonObject Entry(JsonObject declaration, string name) => declaration["policy"]![name]!.AsObject();

    /// <summary>Returns the pin of a policy entry.</summary>
    internal static JsonObject Pin(JsonObject declaration, string entry) => Entry(declaration, entry)["pinnedBy"]!.AsObject();

    /// <summary>Returns the values of an observed app.</summary>
    internal static JsonObject Values(JsonObject observation, string app)
        => observation["apps"]!.AsArray().Select(item => item!.AsObject()).First(item => item["name"]!.GetValue<string>() == app)["values"]!.AsObject();

    /// <summary>Returns an observed app.</summary>
    internal static JsonObject App(JsonObject observation, string app)
        => observation["apps"]!.AsArray().Select(item => item!.AsObject()).First(item => item["name"]!.GetValue<string>() == app);

    /// <summary>Returns the environment of an observed standby stack.</summary>
    internal static JsonObject Environment(JsonObject observation, string stack)
        => observation["stacks"]!.AsArray().Select(item => item!.AsObject()).First(item => item["name"]!.GetValue<string>() == stack)["env"]!.AsObject();

    /// <summary>Replaces a member with a value written as JSON.</summary>
    internal static void Set(JsonObject owner, string name, string json) => owner[name] = JsonNode.Parse(json);
}
