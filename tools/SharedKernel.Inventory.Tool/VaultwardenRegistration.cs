using System.Net;
using System.Text.Json.Nodes;
using SharedKernel.Cryptography;

namespace SharedKernel.Inventory.Tool;

/// <summary>Creates an account the way a client does on sign-up: a random user key protected by the stretched master key, and an RSA key pair whose private half the user key protects. The server stores the hash and the encrypted blobs only.</summary>
internal static class VaultwardenRegistration
{
    /// <summary>Builds the registration body.</summary>
    /// <param name="email">The account address.</param>
    /// <param name="name">The display name.</param>
    /// <param name="password">The master password as UTF-8 bytes.</param>
    /// <param name="kdf">The validated settings that the new account will announce.</param>
    internal static JsonObject Payload(string email, string name, byte[] password, BitwardenKdf kdf)
    {
        var master = BitwardenKeys.MasterKey(password, email, kdf);
        byte[]? privateKey = null;
        try
        {
            using var stretched = BitwardenKeys.Stretch(master);
            using var user = BitwardenKey.Generate();
            BitwardenRsa.Generate(out var publicKey, out privateKey);
            return new JsonObject
            {
                ["email"] = email.Trim(),
                ["name"] = name,
                ["masterPasswordHash"] = BitwardenKeys.MasterPasswordHash(master, password),
                ["masterPasswordHint"] = null,
                ["userSymmetricKey"] = BitwardenEncString.Encrypt(user.Bytes, stretched),
                ["kdf"] = kdf.Type,
                ["kdfIterations"] = kdf.Iterations,
                ["kdfMemory"] = kdf.Argon2id ? kdf.MemoryMebibytes : null,
                ["kdfParallelism"] = kdf.Argon2id ? kdf.Parallelism : null,
                ["userAsymmetricKeys"] = new JsonObject { ["publicKey"] = Convert.ToBase64String(publicKey), ["encryptedPrivateKey"] = BitwardenEncString.Encrypt(privateKey, user) }
            };
        }
        finally
        {
            VaultwardenWipe.Zero(master);
            if (privateKey is not null)
            {
                VaultwardenWipe.Zero(privateKey);
            }
        }
    }

    /// <summary>Registers the account and returns whether the server accepted it. A refusal means the address is taken or registration is closed.</summary>
    /// <param name="api">The server client.</param>
    /// <param name="payload">The registration body.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="HttpRequestException">The server answered with neither acceptance nor refusal.</exception>
    internal static async Task<bool> Register(VaultwardenApi api, JsonObject payload, CancellationToken ct)
    {
        var status = await api.Register(payload, ct).ConfigureAwait(false);
        if (status is HttpStatusCode.OK or HttpStatusCode.NoContent)
        {
            return true;
        }

        return status is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden or HttpStatusCode.NotFound
            ? false
            : throw new HttpRequestException($"The server answered {(int)status}.", null, status);
    }
}
