using System.Text.Json.Nodes;
using SharedKernel.Cryptography;

namespace SharedKernel.Inventory.Tool;

/// <summary>An item as the server holds it, decrypted. The raw document is kept so that an update changes only the attributes that the site owns. It is a class, not a record, so that no generated text can print a value.</summary>
internal sealed class VaultwardenCipher
{
    private readonly BitwardenKey? ownKey;

    /// <summary>Initializes a decrypted item.</summary>
    /// <param name="raw">The document as the server sent it.</param>
    /// <param name="key">The key that protects the item's fields.</param>
    /// <param name="ownsKey">Whether the item has a key of its own, which this instance must wipe.</param>
    internal VaultwardenCipher(JsonObject raw, BitwardenKey key, bool ownsKey)
    {
        Raw = raw;
        Key = key;
        ownKey = ownsKey ? key : null;
    }

    /// <summary>Gets the document as the server sent it.</summary>
    internal JsonObject Raw { get; }

    /// <summary>Gets the key that protects the item's fields.</summary>
    internal BitwardenKey Key { get; }

    /// <summary>Gets the item id.</summary>
    internal required string Id { get; init; }

    /// <summary>Gets the item type: 1 for a login, 2 for a secure note.</summary>
    internal required int Type { get; init; }

    /// <summary>Gets the decrypted name.</summary>
    internal required string Name { get; init; }

    /// <summary>Gets the ids of the collections that hold the item.</summary>
    internal required IReadOnlyList<string> Collections { get; init; }

    /// <summary>Gets the decrypted login user name.</summary>
    internal string? Username { get; init; }

    /// <summary>Gets the decrypted login password.</summary>
    internal string? Password { get; init; }

    /// <summary>Gets the decrypted login addresses.</summary>
    internal IReadOnlyList<string> Uris { get; init; } = [];

    /// <summary>Gets the decrypted notes.</summary>
    internal string? Notes { get; init; }

    /// <summary>Gets the decrypted custom fields.</summary>
    internal IReadOnlyList<(string Name, string Value, int Type)> Fields { get; init; } = [];

    /// <summary>Overwrites the item's own key, if it has one.</summary>
    internal void Wipe()
    {
        if (ownKey is not null)
        {
            VaultwardenWipe.Release(ownKey);
        }
    }

    /// <inheritdoc />
    public override string ToString() => "Vaultwarden item";
}
