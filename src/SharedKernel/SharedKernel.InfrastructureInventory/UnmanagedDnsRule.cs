namespace SharedKernel.InfrastructureInventory;

/// <summary>A reasoned exception for matching undeclared DNS records.</summary>
/// <param name="Pattern">The owner name glob.</param>
/// <param name="Type">The record type.</param>
/// <param name="Reason">Why the record is managed elsewhere.</param>
public sealed record UnmanagedDnsRule(string Pattern, string Type, string Reason)
{
    /// <summary>Matches the DNS owner against the site's shell-style glob for the specified record type.</summary>
    /// <param name="owner">The native DNS owner.</param>
    /// <param name="recordType">The native record type.</param>
    /// <returns>Whether this rule accounts for the record.</returns>
    public bool Matches(string owner, string recordType)
    {
        if (!string.Equals(Type, recordType, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var name = PrimaryDnsZone.CanonicalName(owner);
        var pattern = PrimaryDnsZone.CanonicalName(Pattern);
        var matched = new bool[name.Length + 1];
        matched[0] = true;
        for (var index = 0; index < pattern.Length; index++)
        {
            var symbol = pattern[index];
            if (symbol == '*')
            {
                for (var length = 1; length <= name.Length; length++)
                {
                    matched[length] |= matched[length - 1];
                }

                continue;
            }

            var end = ClassEnd(pattern, index);
            for (var length = name.Length; length > 0; length--)
            {
                var character = name[length - 1];
                matched[length] = matched[length - 1] && (end > index
                    ? InClass(pattern.AsSpan(index + 1, end - index - 1), character) : symbol == '?' || symbol == character);
            }

            matched[0] = false;
            index = Math.Max(index, end);
        }

        return matched[^1];
    }

    private static int ClassEnd(string pattern, int index)
    {
        if (pattern[index] != '[' || index + 1 >= pattern.Length)
        {
            return -1;
        }

        var first = index + 1;
        if (pattern[first] == '!')
        {
            first++;
        }

        if (first < pattern.Length && pattern[first] == ']')
        {
            first++;
        }

        return pattern.IndexOf(']', first, StringComparison.Ordinal);
    }

    private static bool InClass(ReadOnlySpan<char> values, char character)
    {
        var negated = values[0] == '!';
        var index = negated ? 1 : 0;
        while (index < values.Length)
        {
            var lower = values[index++];
            var upper = lower;
            if (index + 1 < values.Length && values[index] == '-')
            {
                upper = values[index + 1];
                index += 2;
            }

            if (character >= lower && character <= upper)
            {
                return !negated;
            }
        }

        return negated;
    }
}
