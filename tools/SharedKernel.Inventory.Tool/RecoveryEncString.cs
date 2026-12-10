namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the shape of a Bitwarden encrypted string without a key, so that an item that is present can be told from one that the restore left empty or mangled.</summary>
internal static class RecoveryEncString
{
    /// <summary>
    /// Returns whether a value is <c>2.&lt;iv&gt;|&lt;ciphertext&gt;|&lt;mac&gt;</c>, type 2 (AES-256-CBC with HMAC-SHA-256): a 16-byte initialization vector, a nonempty ciphertext of whole 16-byte
    /// blocks and a 32-byte authentication code, each in base64. It proves the shape and decrypts nothing.
    /// </summary>
    /// <param name="value">The value as the server returned it.</param>
    internal static bool IsWellFormed(string? value)
    {
        if (value is null || !value.StartsWith("2.", StringComparison.Ordinal))
        {
            return false;
        }

        var parts = value[2..].Split('|');
        if (parts.Length != 3)
        {
            return false;
        }

        var bytes = new byte[3][];
        for (var index = 0; index < 3; index++)
        {
            var buffer = new byte[parts[index].Length];
            if (!Convert.TryFromBase64String(parts[index], buffer, out var written))
            {
                return false;
            }

            bytes[index] = buffer[..written];
        }

        return bytes[0].Length == 16 && bytes[1].Length is > 0 && bytes[1].Length % 16 == 0 && bytes[2].Length == 32;
    }
}
