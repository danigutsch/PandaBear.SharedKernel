using SharedKernel.Cryptography;

namespace SharedKernel.Inventory.Tool;

/// <summary>Everything a site declares about its shared vault items.</summary>
/// <param name="Origin">The server origin.</param>
/// <param name="DeviceId">The device identity of the tool's sessions.</param>
/// <param name="Email">The address of the non-human sync account.</param>
/// <param name="Name">The display name that a registered account receives.</param>
/// <param name="PasswordVariable">The environment variable that holds the master password, or <see langword="null"/>.</param>
/// <param name="PasswordSecret">The encrypted-store reference that holds the master password, or <see langword="null"/>.</param>
/// <param name="Kdf">The key derivation settings that the account must announce and that a new account receives.</param>
/// <param name="MaximumMemoryMebibytes">The declared ceiling for Argon2id memory.</param>
/// <param name="Register">Whether apply may register the account when it does not exist.</param>
/// <param name="Organization">The organization name.</param>
/// <param name="CreateOrganization">Whether apply may create the organization when the account belongs to none by that name.</param>
/// <param name="Collection">The collection that holds the items.</param>
/// <param name="Items">The declared items.</param>
internal sealed record VaultwardenSite(Uri Origin, string DeviceId, string Email, string Name, string? PasswordVariable, string? PasswordSecret, BitwardenKdf Kdf,
    int MaximumMemoryMebibytes, bool Register, string Organization, bool CreateOrganization, string Collection, IReadOnlyList<VaultwardenItem> Items);
