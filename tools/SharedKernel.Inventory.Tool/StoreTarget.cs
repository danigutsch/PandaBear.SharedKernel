using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool;

/// <summary>The two keys of one encrypted file that receive a minted certificate and its private key.</summary>
/// <param name="Reference">The two keys, or <see langword="null"/> when none were asked for.</param>
/// <param name="Problem">Why the options are unusable, or <see langword="null"/>.</param>
internal sealed record StoreTarget((SecretRef Certificate, SecretRef Key)? Reference, string? Problem)
{
    /// <summary>Reads the two option values; both or neither, in one YAML or JSON file, as different keys.</summary>
    /// <param name="certificate">The certificate key option, or <see langword="null"/>.</param>
    /// <param name="key">The private key option, or <see langword="null"/>.</param>
    /// <returns>The target, or <see langword="null"/> when neither option was given.</returns>
    internal static StoreTarget? Read(string? certificate, string? key)
    {
        if (certificate is null && key is null)
        {
            return null;
        }

        var left = certificate is null ? default : SecretRef.Create(certificate);
        var right = key is null ? default : SecretRef.Create(key);
        return certificate is null || key is null ? new(null, "Give both the certificate and the private key option, in the same encrypted file.")
            : left.IsFailure || right.IsFailure || left.Value.File.Format is null || left.Value.File.Value != right.Value.File.Value || left.Value.KeyPath == right.Value.KeyPath
                ? new(null, "The certificate and private key options are '<file>#<key path>' of one file named '*.sops.yaml', '*.sops.yml' or '*.sops.json', with different key paths.")
                : new((left.Value, right.Value), null);
    }
}
