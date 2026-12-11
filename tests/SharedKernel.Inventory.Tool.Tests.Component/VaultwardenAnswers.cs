using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Builds hostile or surprising server answers from a genuine one.</summary>
internal static class VaultwardenAnswers
{
    /// <summary>Corrupts a genuine answer in the named way.</summary>
    /// <param name="shape">The corruption.</param>
    /// <param name="body">The genuine body.</param>
    internal static JsonNode? Corrupt(string shape, JsonNode? body)
    {
        switch (shape)
        {
            case "no-key":
                body!.AsObject().Remove("Key");
                return body;
            case "bad-private-key":
                body!["PrivateKey"] = "2.AAAAAAAAAAAAAAAAAAAAAA==|AAAAAAAAAAAAAAAAAAAAAA==|AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";
                return body;
            case "no-id":
                body!["data"]![0]!.AsObject().Remove("id");
                return body;
            case "token-not-text":
                body!["access_token"] = 5;
                return body;
            case "no-profile-id":
                body!["profile"]!["id"] = null;
                return body;
            case "two-organizations":
                var organizations = body!["profile"]!["organizations"]!.AsArray();
                organizations.Add(organizations[0]!.DeepClone());
                return body;
            case "organization-key-garbage":
                body!["profile"]!["organizations"]![0]!["key"] = "4.AAAA";
                return body;
            default:
                return new JsonObject();
        }
    }

    /// <summary>Makes a live item differ from its declaration in the named way.</summary>
    /// <param name="cipher">The live item.</param>
    /// <param name="difference">The difference.</param>
    /// <param name="key">The organization key.</param>
    internal static void Differ(JsonObject cipher, string difference, Cryptography.BitwardenKey key)
    {
        switch (difference)
        {
            case "field visibility" when cipher["type"]!.GetValue<int>() == 2:
                cipher["fields"]![0]!["type"] = 0;
                break;
            case "field" when cipher["type"]!.GetValue<int>() == 2:
                cipher["fields"] = new JsonArray();
                break;
            case "username" when cipher["type"]!.GetValue<int>() == 1:
                cipher["login"]!["username"] = Cryptography.BitwardenEncString.EncryptText("someone-else", key);
                break;
            case "address" when cipher["type"]!.GetValue<int>() == 1:
                cipher["login"]!["uris"] = new JsonArray();
                break;
            case "notes":
                cipher["notes"] = Cryptography.BitwardenEncString.EncryptText("a note", key);
                break;
            default:
                break;
        }
    }
}
