using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An authenticator device of the in-memory Authentik instance.</summary>
/// <param name="Endpoint">The path segment of the device class.</param>
/// <param name="Pk">The key of the device.</param>
/// <param name="Owner">The key of the owning user.</param>
/// <param name="OwnerName">The username of the owning user.</param>
/// <param name="Name">The name of the device.</param>
/// <param name="Confirmed">Whether the person confirmed the device.</param>
/// <param name="Codes">The code values of a paper-code device.</param>
/// <param name="ModelName">The device class as Authentik names it.</param>
internal sealed record FakeDevice(string Endpoint, string Pk, long Owner, string OwnerName, string Name, bool Confirmed, string[] Codes, string ModelName)
{
    /// <summary>Gets the row of the combined listing, which does not name the owner.</summary>
    internal JsonObject Summary() => new() { ["pk"] = Pk, ["name"] = Name, ["verbose_name"] = Endpoint + " device", ["meta_model_name"] = ModelName, ["created"] = "2026-02-02T00:00:00Z" };

    /// <summary>Gets the row of a class listing or detail; WebAuthn and detail rows nest the user, TOTP rows carry its key.</summary>
    internal JsonObject Detail(long owner, bool nested, bool codes)
    {
        var row = new JsonObject
        {
            ["pk"] = Pk,
            ["name"] = Name,
            ["confirmed"] = Confirmed,
            ["user"] = nested ? new JsonObject { ["pk"] = owner, ["username"] = OwnerName } : owner
        };
        if (codes)
        {
            row["token_set"] = new JsonArray([.. Codes.Select(code => (JsonNode)new JsonObject { ["token"] = code })]);
        }

        return row;
    }
}
