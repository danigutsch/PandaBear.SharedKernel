using System.Security.Cryptography;
using System.Text.Json.Nodes;
using SharedKernel.Cryptography;

namespace SharedKernel.Inventory.Tool;

/// <summary>Finds the organization that an account belongs to, opens its key, and creates one when the declaration allows it.</summary>
internal static class VaultwardenOrganizations
{
    /// <summary>Returns the organization with that name (compared without regard to case), or <see langword="null"/> when the account belongs to none.</summary>
    /// <param name="api">The signed-in client.</param>
    /// <param name="session">The account's keys.</param>
    /// <param name="name">The organization name.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="InvalidDataException">The answer is malformed or the organization's key does not open.</exception>
    internal static async Task<VaultwardenOrganization?> Find(VaultwardenApi api, VaultwardenSession session, string name, CancellationToken ct)
    {
        var sync = await api.Send(HttpMethod.Get, "api/sync?excludeDomains=true", null, ct).ConfigureAwait(false) as JsonObject;
        session.UserId = sync?["profile"]?["id"]?.GetValue<string>() ?? throw new InvalidDataException("The server's profile holds no account id.");
        var organizations = sync?["profile"]?["organizations"] as JsonArray ?? [];
        var matches = organizations.OfType<JsonObject>().Where(item => string.Equals(item["name"]?.GetValue<string>(), name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count > 1)
        {
            throw new InvalidDataException("The account belongs to several organizations with the declared name.");
        }

        if (matches.Count == 0)
        {
            return null;
        }

        try
        {
            var id = matches[0]["id"]!.GetValue<string>();
            var keyBytes = BitwardenRsa.Unwrap(matches[0]["key"]!.GetValue<string>(), session.PrivateKey);
            try
            {
                return new VaultwardenOrganization(id, keyBytes, matches[0]["type"] is JsonValue { } role && role.TryGetValue<int>(out var number) ? number : null, matches[0]["permissions"]?["editAnyCollection"] is JsonValue { } edit && edit.TryGetValue<bool>(out var allowed) && allowed);
            }
            finally
            {
                VaultwardenWipe.Zero(keyBytes);
            }
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException or NullReferenceException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException("The organization's key does not open with the account's keys.");
        }
    }

    /// <summary>Creates an organization owned by the account, with the declared collection as its first collection.</summary>
    /// <param name="api">The signed-in client.</param>
    /// <param name="session">The account's keys.</param>
    /// <param name="email">The billing address.</param>
    /// <param name="name">The organization name.</param>
    /// <param name="collection">The name of the first collection.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="InvalidDataException">The answer is malformed.</exception>
    internal static async Task<VaultwardenOrganization> Create(VaultwardenApi api, VaultwardenSession session, string email, string name, string collection, CancellationToken ct)
    {
        using var key = BitwardenKey.Generate();
        byte[]? privateKey = null;
        try
        {
            BitwardenRsa.Generate(out var publicKey, out privateKey);
            var body = new JsonObject
            {
                ["name"] = name,
                ["billingEmail"] = email.Trim(),
                ["planType"] = 0,
                ["collectionName"] = BitwardenEncString.EncryptText(collection, key),
                ["key"] = BitwardenRsa.Wrap(key.Bytes, BitwardenRsa.PublicKeyOf(session.PrivateKey)),
                ["keys"] = new JsonObject { ["publicKey"] = Convert.ToBase64String(publicKey), ["encryptedPrivateKey"] = BitwardenEncString.Encrypt(privateKey, key) }
            };
            var answer = await api.Send(HttpMethod.Post, "api/organizations", body, ct).ConfigureAwait(false) as JsonObject;
            return new VaultwardenOrganization(answer?["id"]?.GetValue<string>() ?? throw new InvalidDataException("The server created no organization."), key.Bytes);
        }
        finally
        {
            if (privateKey is not null)
            {
                VaultwardenWipe.Zero(privateKey);
            }
        }
    }
}
