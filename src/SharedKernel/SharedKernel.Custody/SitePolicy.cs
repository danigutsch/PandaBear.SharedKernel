using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Secrets;

namespace SharedKernel.Custody;

/// <summary>
/// The recipient policy that a site declares for its encrypted files: every file that the credentials path decrypts or writes must be declared, and the age
/// recipients in its sops metadata must be exactly the declared group, as <c>check-secrets</c> and the protected commands require. The check runs before
/// any decryption and before any replacement, so a file that was re-encrypted to another key is never trusted with a read or a write.
/// </summary>
internal sealed class SitePolicy
{
    private readonly Dictionary<string, AgeRecipientSet> expected;

    private SitePolicy(Dictionary<string, AgeRecipientSet> expected) => this.expected = expected;

    /// <summary>Reads the declaration of the site that the credentials document names.</summary>
    /// <param name="siteFile">The absolute path of the site YAML.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="CustodyRefusalException">The declaration cannot be read or is invalid.</exception>
    internal static async Task<SitePolicy> Load(string siteFile, CancellationToken ct)
    {
        var loaded = await InventoryYamlReader.ReadFile(siteFile, ct).ConfigureAwait(false);
        if (loaded.IsFailure)
        {
            throw new CustodyRefusalException("The site declaration named by the credentials document cannot be read or is invalid.");
        }

        var groups = loaded.Value.RecipientGroups.ToDictionary(static group => group.Id, static group => group.ExpectedRecipients().Value, StringComparer.Ordinal);
        return new SitePolicy(loaded.Value.Secrets.ToDictionary(static secret => secret.Path, secret => groups[secret.RecipientGroup], StringComparer.Ordinal));
    }

    /// <summary>Requires the declared recipients on a file before anything is decrypted from it or replaced in it.</summary>
    /// <param name="declaredPath">The store-relative path of the file as the site declares it.</param>
    /// <param name="absoluteFile">The file to check, which may be a temporary copy of another revision.</param>
    /// <param name="ct">Cancels the check.</param>
    /// <exception cref="CustodyRefusalException">The file is not declared, cannot be read or does not match its recipient group.</exception>
    internal async Task Check(string declaredPath, string absoluteFile, CancellationToken ct)
    {
        if (!expected.TryGetValue(declaredPath, out var group))
        {
            throw new CustodyRefusalException("An encrypted file is not declared in the site's recipient policy.");
        }

        var metadata = await SopsFileReader.ReadDirectAgeRecipients(absoluteFile, ct).ConfigureAwait(false);
        if (!metadata.TryGetValue(out var recipients))
        {
            throw new CustodyRefusalException("The recipient metadata of an encrypted file cannot be read.");
        }

        if (!RecipientVerification.CompareRecipients(recipients, group).IsExact)
        {
            throw new CustodyRefusalException("An encrypted file does not match the site's declared recipient policy.");
        }
    }
}
