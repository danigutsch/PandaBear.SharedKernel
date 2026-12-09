namespace SharedKernel.InfrastructureInventory;

/// <summary>Checks Syncthing's canonical base32 encoding and its four Luhn mod 32 check digits.</summary>
internal static class SyncthingDeviceId
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>Checks the shape, hash padding and check digits of a native device ID.</summary>
    internal static bool IsValid(string value)
    {
        if (value.Length != 63)
        {
            return false;
        }

        var groups = value.Split('-');
        if (groups.Length != 8 || groups.Any(group => group.Length != 7))
        {
            return false;
        }

        var characters = string.Concat(groups);
        return (characters[^2] is 'A' or 'Q') && Enumerable.Range(0, 4)
            .All(index => ValidBlock(characters.AsSpan(index * 14, 14)));
    }

    private static bool ValidBlock(ReadOnlySpan<char> block)
    {
        var sum = 0;
        for (var index = 0; index < 13; index++)
        {
            var digit = Alphabet.IndexOf(block[index], StringComparison.Ordinal);
            if (digit < 0)
            {
                return false;
            }

            var addend = digit * (1 + index % 2);
            sum += addend / 32 + addend % 32;
        }

        return Alphabet[(32 - sum % 32) % 32] == block[13];
    }
}
