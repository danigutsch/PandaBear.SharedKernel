using System.Security.Cryptography;
using System.Text.Json.Nodes;
using SharedKernel.Cryptography;

namespace SharedKernel.Inventory.Tool;

/// <summary>Finds and creates the collection that holds the declared items. Collection names are encrypted with the organization key, so they are compared after decryption.</summary>
internal static class VaultwardenCollections
{
    /// <summary>Returns the id of the collection with that name, or <see langword="null"/> when there is none.</summary>
    /// <param name="api">The signed-in client.</param>
    /// <param name="organization">The organization and its key.</param>
    /// <param name="name">The collection name.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="InvalidDataException">The answer is malformed, or several collections share the name, which only a person can resolve.</exception>
    internal static async Task<string?> Find(VaultwardenApi api, VaultwardenOrganization organization, string name, CancellationToken ct)
    {
        var answer = await api.Send(HttpMethod.Get, $"api/organizations/{organization.Id}/collections", null, ct).ConfigureAwait(false) as JsonObject;
        var matches = new List<string>();
        foreach (var item in (answer?["data"] as JsonArray ?? throw new InvalidDataException("The collection list is malformed.")).OfType<JsonObject>())
        {
            if (Name(item, organization.Key) == name)
            {
                matches.Add(item["id"] is JsonValue { } id && id.TryGetValue<string>(out var text) ? text : throw new InvalidDataException("The collection list is malformed."));
            }
        }

        return matches.Count > 1 ? throw new InvalidDataException($"{matches.Count} collections share the declared name; delete the extras in the web vault, then run again.") : matches.SingleOrDefault();
    }

    /// <summary>Creates the collection and returns its id. The account is an administrator, so it needs no member entry.</summary>
    /// <param name="api">The signed-in client.</param>
    /// <param name="organization">The organization and its key.</param>
    /// <param name="name">The collection name.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="InvalidDataException">The answer holds no id.</exception>
    internal static async Task<string> Create(VaultwardenApi api, VaultwardenOrganization organization, string name, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["name"] = BitwardenEncString.EncryptText(name, organization.Key),
            ["externalId"] = null,
            ["groups"] = new JsonArray(),
            ["users"] = new JsonArray()
        };
        var answer = await api.Send(HttpMethod.Post, $"api/organizations/{organization.Id}/collections", body, ct).ConfigureAwait(false) as JsonObject;
        return answer?["id"]?.GetValue<string>() ?? throw new InvalidDataException("The server created no collection.");
    }

    // A name that the organization key cannot open belongs to a collection that someone else keeps; it never matches.
    private static string? Name(JsonObject item, BitwardenKey key)
    {
        try
        {
            return BitwardenEncString.DecryptText(item["name"]!.GetValue<string>(), key);
        }
        catch (Exception ex) when (ex is CryptographicException or NullReferenceException or InvalidOperationException)
        {
            return null;
        }
    }
}
