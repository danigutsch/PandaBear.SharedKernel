using SharedKernel.Cryptography;

namespace SharedKernel.Inventory.Tool;

/// <summary>An organization that the account belongs to, with the key that protects its items. <see cref="Wipe"/> overwrites the key. It is a class so that no generated text can print the key.</summary>
internal sealed class VaultwardenOrganization
{
    /// <summary>Initializes an organization and takes a private copy of its key.</summary>
    /// <param name="id">The organization id.</param>
    /// <param name="keyBytes">The organization's 64 key bytes.</param>
    /// <param name="role">The account's role in the organization, when the server reports one.</param>
    /// <param name="editAnyCollection">Whether the server reports the right to edit any collection.</param>
    internal VaultwardenOrganization(string id, ReadOnlySpan<byte> keyBytes, int? role = null, bool editAnyCollection = false)
    {
        Id = id;
        Role = role;
        EditAnyCollection = editAnyCollection;
        Key = new BitwardenKey(keyBytes);
    }

    /// <summary>Gets the account's role as the server reports it (0 owner, 1 administrator, 2 user, 3 manager, 4 custom, which Vaultwarden also uses to show a manager), or <see langword="null"/> when it reports none.</summary>
    internal int? Role { get; }

    /// <summary>Gets a value indicating whether the server reports that the account may edit any collection.</summary>
    internal bool EditAnyCollection { get; }

    /// <summary>Gets the organization id.</summary>
    internal string Id { get; }

    /// <summary>Gets the organization's symmetric key.</summary>
    internal BitwardenKey Key { get; }

    /// <summary>Overwrites the key.</summary>
    internal void Wipe() => VaultwardenWipe.Release(Key);

    /// <inheritdoc />
    public override string ToString() => "Vaultwarden organization";
}
