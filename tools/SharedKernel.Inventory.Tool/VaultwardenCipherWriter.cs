using System.Text.Json.Nodes;
using SharedKernel.Cryptography;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the documents that create or change an item. An update starts from the item as the server holds it and overlays only the attributes the site declares, so a second factor, a passkey, a custom field or an extra address that a person added survives.</summary>
internal static class VaultwardenCipherWriter
{
    private const int UriMatchHost = 1;
    private const int HiddenField = 1;

    /// <summary>Gets the item type number that the server uses for a declared kind.</summary>
    /// <param name="kind">The declared kind.</param>
    internal static int TypeOf(VaultwardenItemKind kind) => kind == VaultwardenItemKind.Login ? 1 : 2;

    /// <summary>Builds the document of a new item.</summary>
    /// <param name="item">The declared item.</param>
    /// <param name="value">The decrypted value.</param>
    /// <param name="organizationId">The organization id.</param>
    /// <param name="userId">The writing account.</param>
    /// <param name="key">The organization key.</param>
    internal static JsonObject Create(VaultwardenItem item, string value, string organizationId, string userId, BitwardenKey key)
    {
        var document = new JsonObject
        {
            ["type"] = TypeOf(item.Kind),
            ["organizationId"] = organizationId,
            ["encryptedFor"] = userId,
            ["folderId"] = null,
            ["favorite"] = false,
            ["reprompt"] = 0,
            ["name"] = BitwardenEncString.EncryptText(item.Name, key),
            ["notes"] = item.Notes is null ? null : BitwardenEncString.EncryptText(item.Notes, key),
        };
        if (item.Kind == VaultwardenItemKind.Login)
        {
            document["login"] = new JsonObject
            {
                ["username"] = item.Username is null ? null : BitwardenEncString.EncryptText(item.Username, key),
                ["password"] = BitwardenEncString.EncryptText(value, key),
                ["totp"] = null,
                ["uris"] = Uris([], item.Uri, key)
            };
            document["fields"] = new JsonArray();
        }
        else
        {
            document["secureNote"] = new JsonObject { ["type"] = 0 };
            document["fields"] = new JsonArray(Field(item.Field!, value, key));
        }

        return document;
    }

    /// <summary>Overlays the declared attributes onto the live document and returns the document to send. The item's own key, if it has one, stays.</summary>
    /// <param name="live">The decrypted live item.</param>
    /// <param name="item">The declared item.</param>
    /// <param name="value">The decrypted value.</param>
    /// <param name="userId">The writing account.</param>
    internal static JsonObject Merge(VaultwardenCipher live, VaultwardenItem item, string value, string userId)
    {
        var document = (JsonObject)live.Raw.DeepClone();
        var key = live.Key;
        document["encryptedFor"] = userId;
        document["name"] = BitwardenEncString.EncryptText(item.Name, key);
        if (item.Notes is not null)
        {
            document["notes"] = BitwardenEncString.EncryptText(item.Notes, key);
        }

        if (item.Kind == VaultwardenItemKind.Login)
        {
            var login = document["login"] as JsonObject ?? new JsonObject();
            if (item.Username is not null)
            {
                login["username"] = BitwardenEncString.EncryptText(item.Username, key);
            }

            if (!item.SeedOnly)
            {
                login["password"] = BitwardenEncString.EncryptText(value, key);
            }

            login["uris"] = Uris(login["uris"] as JsonArray ?? [], item.Uri is { } uri && !live.Uris.Contains(uri, StringComparer.Ordinal) ? uri : null, key);
            document["login"] = login;
            return document;
        }

        document["secureNote"] ??= new JsonObject { ["type"] = 0 };
        document["fields"] = MergeFields(document["fields"] as JsonArray ?? [], live, item, value, key);
        return document;
    }

    private static JsonArray MergeFields(JsonArray existing, VaultwardenCipher live, VaultwardenItem item, string value, BitwardenKey key)
    {
        var merged = new JsonArray();
        for (var i = 0; i < existing.Count; i++)
        {
            if (i >= live.Fields.Count || live.Fields[i].Name != item.Field || item.SeedOnly)
            {
                merged.Add(existing[i]!.DeepClone());
            }
        }

        if (!item.SeedOnly || !live.Fields.Any(field => field.Name == item.Field))
        {
            merged.Add((JsonNode)Field(item.Field!, value, key));
        }

        return merged;
    }

    private static JsonArray Uris(JsonArray existing, string? added, BitwardenKey key)
    {
        var uris = (JsonArray)existing.DeepClone();
        if (added is not null)
        {
            uris.Add((JsonNode)new JsonObject { ["uri"] = BitwardenEncString.EncryptText(added, key), ["match"] = UriMatchHost });
        }

        return uris;
    }

    private static JsonObject Field(string name, string value, BitwardenKey key)
        => new() { ["name"] = BitwardenEncString.EncryptText(name, key), ["value"] = BitwardenEncString.EncryptText(value, key), ["type"] = HiddenField };
}
