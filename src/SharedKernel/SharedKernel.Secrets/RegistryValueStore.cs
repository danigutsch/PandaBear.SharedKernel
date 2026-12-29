using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SharedKernel.Secrets;

/// <summary>
/// Writes the value of one declared credential to its encrypted file with sops. The data key, the recipients and every
/// other value stay, and the file is replaced only when it is unchanged since it was read.
/// </summary>
internal static class RegistryValueStore
{
    /// <summary>Stores the value with sops, or returns <see langword="false"/> and writes nothing when the file already stores it.</summary>
    /// <exception cref="InvalidOperationException">The file, the identity or the key is refused, or sops failed.</exception>
    public static async Task<bool> Store(string root, SecretsPrograms programs, RegistryCredential credential, string identityPath, ReadOnlyMemory<byte> value, CancellationToken cancellationToken)
    {
        var target = await RewriteTarget.Read(root, programs, credential.File.Value, cancellationToken).ConfigureAwait(false);
        target.RefuseWeakened();
        if (!target.Verification.IsExact)
        {
            throw new InvalidOperationException($"{target.Path}: its recipients are not exactly its rule's; run 'recipients update {target.Path}' first.");
        }

        var identity = AgeIdentityRef.Create(identityPath);
        var reference = SecretRef.Create($"{credential.File.Value}#{credential.Key}");
        if (identity.IsFailure || reference.IsFailure)
        {
            throw new InvalidOperationException((identity.IsFailure ? identity.ErrorDetails?.Detail : reference.ErrorDetails?.Detail) ?? "The identity file or the key is invalid.");
        }

        var sops = programs.Sops();
        var document = Encoding.UTF8.GetString(target.Bytes);
        if (SopsDocumentNames.TopLevel(document, target.Format)?.Contains(credential.Key, StringComparer.Ordinal) == true)
        {
            if (HoldsSeveralValues(document, target.Format, credential.Key))
            {
                throw new InvalidOperationException($"{target.Path}#{credential.Key} holds a list or a map, and one value would replace all of it. Change it with 'edit {target.Path}'. Nothing was written.");
            }

            var stored = await sops.DecryptValue(root, reference.Value, identity.Value, cancellationToken).ConfigureAwait(false);
            if (stored.IsFailure)
            {
                throw NothingWritten(stored.ErrorDetails?.Detail);
            }

            using var secret = stored.Value;
            if (CryptographicOperations.FixedTimeEquals(secret.AsSpan(), value.Span))
            {
                return false;
            }
        }

        var updated = await sops.SetValue(target.Bytes, target.Format, identity.Value, reference.Value, value, cancellationToken).ConfigureAwait(false);
        await target.Replace(updated.IsSuccess ? updated.Value : throw NothingWritten(updated.ErrorDetails?.Detail), cancellationToken).ConfigureAwait(false);
        return true;
    }

    // WHY: sops set replaces whatever the key holds, so a map or a list under it would lose its other values.
    private static bool HoldsSeveralValues(string document, SopsFormat format, string key)
    {
        if (format == SopsFormat.Json)
        {
            using var json = JsonDocument.Parse(document);
            return json.RootElement.GetProperty(key).ValueKind is JsonValueKind.Object or JsonValueKind.Array;
        }

        var name = key + ":";
        return document.Split('\n').Any(line => line.StartsWith(name, StringComparison.Ordinal) && line.AsSpan(name.Length).Trim().Length == 0);
    }

    private static InvalidOperationException NothingWritten(string? detail) => new($"{detail ?? "sops failed."} Nothing was written.");
}
