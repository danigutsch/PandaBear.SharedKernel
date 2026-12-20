using System.Security.Cryptography;
using System.Text.Json.Nodes;
using SharedKernel.CodeAnalysis;
using SharedKernel.Cryptography;

namespace SharedKernel.Inventory.Tool;

/// <summary>Decrypts the items that the server lists.</summary>
internal static class VaultwardenCipherReader
{
    /// <summary>Returns the decrypted item, or <see langword="null"/> when the organization key cannot open it, which means that someone else keeps it.</summary>
    /// <param name="raw">The document as the server sent it.</param>
    /// <param name="organizationKey">The organization key.</param>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(RuleCategories.Reliability, RuleIds.CA2000, Justification = "The finally block releases the item key through VaultwardenWipe.Release unless the cipher took ownership.")]
    public static VaultwardenCipher? Read(JsonObject raw, BitwardenKey organizationKey)
    {
        BitwardenKey? own = null;
        try
        {
            if (raw["key"] is JsonValue itemKey && itemKey.TryGetValue<string>(out var wrapped))
            {
                var bytes = BitwardenEncString.Decrypt(wrapped, organizationKey);
                try
                {
                    own = new BitwardenKey(bytes);
                }
                finally
                {
                    VaultwardenWipe.Zero(bytes);
                }
            }

            var key = own ?? organizationKey;
            var login = raw["login"] as JsonObject;
            var cipher = new VaultwardenCipher(raw, key, own is not null)
            {
                Id = raw["id"]!.GetValue<string>(),
                Type = raw["type"]!.GetValue<int>(),
                Name = Text(raw["name"], key)!,
                Collections = [.. (raw["collectionIds"] as JsonArray ?? []).Select(static id => id!.GetValue<string>())],
                Username = Text(login?["username"], key),
                Password = Text(login?["password"], key),
                Uris = [.. (login?["uris"] as JsonArray ?? []).OfType<JsonObject>().Select(uri => Text(uri["uri"], key)).OfType<string>()],
                Notes = Text(raw["notes"], key),
                Fields = [.. (raw["fields"] as JsonArray ?? []).OfType<JsonObject>().Select(field => (Text(field["name"], key) ?? string.Empty, Text(field["value"], key) ?? string.Empty, field["type"]?.GetValue<int>() ?? 0))]
            };
            own = null;
            return cipher;
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException or NullReferenceException or InvalidOperationException or FormatException)
        {
            return null;
        }
        finally
        {
            if (own is not null)
            {
                VaultwardenWipe.Release(own);
            }

        }
    }

    private static string? Text(JsonNode? node, BitwardenKey key)
        => node is JsonValue value && value.TryGetValue<string>(out var encrypted) ? BitwardenEncString.DecryptText(encrypted, key) : null;
}
