using System.Security.Cryptography;
using System.Text.Json.Nodes;
using SharedKernel.Cryptography;

namespace SharedKernel.Inventory.Tool;

/// <summary>Signs in with the derived master password hash and opens the account's keys. The server only ever sees the hash.</summary>
internal static class VaultwardenSignIn
{
    /// <summary>Returns the opened session, or <see langword="null"/> when the server refuses the credential. Makes exactly one sign-in attempt.</summary>
    /// <param name="api">The server client.</param>
    /// <param name="email">The account address.</param>
    /// <param name="password">The master password as UTF-8 bytes.</param>
    /// <param name="kdf">The validated key derivation settings.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="InvalidDataException">The server accepted the sign-in but its keys do not open with the derived key.</exception>
    internal static async Task<VaultwardenSession?> Open(VaultwardenApi api, string email, byte[] password, BitwardenKdf kdf, CancellationToken ct)
    {
        var master = BitwardenKeys.MasterKey(password, email, kdf);
        try
        {
            var answer = await api.SignIn(email, BitwardenKeys.MasterPasswordHash(master, password), ct).ConfigureAwait(false);
            return answer is null ? null : Unlock(answer, master);
        }
        finally
        {
            VaultwardenWipe.Zero(master);
        }
    }

    private static VaultwardenSession Unlock(JsonObject answer, byte[] master)
    {
        using var stretched = BitwardenKeys.Stretch(master);
        try
        {
            var userBytes = BitwardenEncString.Decrypt(Text(answer, "Key"), stretched);
            BitwardenKey? user = null;
            try
            {
                user = new BitwardenKey(userBytes);
                var privateKey = BitwardenEncString.Decrypt(Text(answer, "PrivateKey"), user);
                var session = new VaultwardenSession(user, privateKey);
                user = null;
                return session;
            }
            finally
            {
                if (user is not null)
                {
                    VaultwardenWipe.Release(user);
                }

                VaultwardenWipe.Zero(userBytes);
            }
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException)
        {
            throw new InvalidDataException("The server's keys do not open with the derived key.");
        }
    }

    private static string Text(JsonObject answer, string name)
        => answer[name] is JsonValue value && value.TryGetValue<string>(out var text) && text.Length > 0 ? text : throw new InvalidDataException("The server's answer holds no account keys.");
}
