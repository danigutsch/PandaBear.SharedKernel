using SharedKernel.Cryptography;

namespace SharedKernel.Inventory.Tool;

/// <summary>An authenticated account: the user key and the private key that it protects. Disposing overwrites both. It is a class so that no generated text can ever print them.</summary>
internal sealed class VaultwardenSession
{
    /// <summary>Initializes a session. It takes ownership of both keys.</summary>
    /// <param name="userKey">The account's symmetric key.</param>
    /// <param name="privateKey">The account's PKCS#8 private key.</param>
    internal VaultwardenSession(BitwardenKey userKey, byte[] privateKey)
    {
        UserKey = userKey;
        PrivateKey = privateKey;
    }

    /// <summary>Gets the account's symmetric key.</summary>
    internal BitwardenKey UserKey { get; }

    /// <summary>Gets the account's PKCS#8 private key.</summary>
    internal byte[] PrivateKey { get; }

    /// <summary>Gets or sets the account id that the server reports once the account is synchronized; it names the account as the encryptor of every item that it writes.</summary>
    internal string UserId { get; set; } = string.Empty;

    /// <summary>Overwrites both keys.</summary>
    internal void Wipe()
    {
        VaultwardenWipe.Release(UserKey);
        VaultwardenWipe.Zero(PrivateKey);
    }

    /// <inheritdoc />
    public override string ToString() => "Vaultwarden session";
}
