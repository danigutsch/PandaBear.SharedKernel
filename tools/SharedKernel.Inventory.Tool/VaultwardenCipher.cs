using System.Text.Json.Nodes;
using SharedKernel.Cryptography;

namespace SharedKernel.Inventory.Tool;

/// <summary>An item as the server holds it, decrypted. The raw document is kept so that an update changes only the attributes that the site owns. It is a class, not a record, so that no generated text can print a value.</summary>
/// <remarks>Initializes a decrypted item.</remarks>
/// <param name="raw">The document as the server sent it.</param>
/// <param name="key">The key that protects the item's fields.</param>
/// <param name="ownsKey">Whether the item has a key of its own, which this instance must wipe.</param>
internal sealed class VaultwardenCipher(JsonObject raw, BitwardenKey key, bool ownsKey)
{
    private readonly BitwardenKey? ownKey = ownsKey ? key : null;

    /// <summary>Gets the document as the server sent it.</summary>
    public JsonObject Raw { get; } = raw;

    /// <summary>Gets the key that protects the item's fields.</summary>
    public BitwardenKey Key { get; } = key;

    /// <summary>Gets the item id.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the item type: 1 for a login, 2 for a secure note.</summary>
    public required int Type { get; init; }

    /// <summary>Gets the decrypted name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the ids of the collections that hold the item.</summary>
    public required IReadOnlyList<string> Collections { get; init; }

    /// <summary>Gets the decrypted login user name.</summary>
    public string? Username { get; init; }

    /// <summary>Gets the decrypted login password.</summary>
    public string? Password { get; init; }

    /// <summary>Gets the decrypted login addresses.</summary>
    public IReadOnlyList<string> Uris { get; init; } = [];

    /// <summary>Gets the decrypted notes.</summary>
    public string? Notes { get; init; }

    /// <summary>Gets the decrypted custom fields.</summary>
    public IReadOnlyList<(string Name, string Value, int Type)> Fields { get; init; } = [];

    /// <summary>Overwrites the item's own key, if it has one.</summary>
    public void Wipe()
    {
        if (ownKey is not null)
        {
            VaultwardenWipe.Release(ownKey);
        }
    }

    /// <inheritdoc />
    public override string ToString() => "Vaultwarden item";
}
