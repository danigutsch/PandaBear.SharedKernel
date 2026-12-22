namespace SharedKernel.Repositories;

/// <summary>Splits public key lines and OpenSSH allowed signers records.</summary>
internal static class AllowedSignersSyntax
{
    /// <summary>The characters that separate the fields of a line.</summary>
    internal const string Separators = " \t";

    /// <summary>Returns the type and the encoded key of an Ed25519 or SK-Ed25519 public key line.</summary>
    /// <exception cref="InvalidDataException">The line is not a supported key, or a quote is open.</exception>
    internal static (string Algorithm, string Encoded) ParsePublicKey(string publicLine)
    {
        var key = publicLine.AsSpan().TrimStart(Separators);
        var algorithm = Take(ref key, Separators);
        return algorithm is "ssh-ed25519" or "sk-ssh-ed25519@openssh.com"
            ? (algorithm, Take(ref key, Separators))
            : throw new InvalidDataException("Unsupported key type.");
    }

    /// <summary>Whether the options make a direct grant that ends at UTC midnight of the date.</summary>
    internal static bool HasCutoff(string options, string date)
    {
        const string Prefix = "valid-before=";
        var fields = options.AsSpan();
        var bounded = false;
        var sawCutoff = false;
        while (!fields.IsEmpty)
        {
            var field = Take(ref fields, ",");
            if (field.Equals("cert-authority", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!field.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (sawCutoff)
            {
                return false;
            }

            sawCutoff = true;
            var time = field[Prefix.Length..].Trim('"').ToUpperInvariant();
            var digits = time.EndsWith("UTC", StringComparison.Ordinal) ? time[..^3]
                : time.EndsWith('Z', StringComparison.Ordinal) ? time[..^1] : string.Empty;
            bounded = digits == date || digits == date + "0000" || digits == date + "000000";
        }

        return bounded;
    }

    /// <summary>Returns what follows the principal. OpenSSH ends a quoted principal at its closing quote, so it needs an unambiguous boundary.</summary>
    /// <exception cref="InvalidDataException">The record has no unambiguous principal.</exception>
    internal static ReadOnlySpan<char> AfterPrincipal(ReadOnlySpan<char> line)
    {
        var cut = line.IndexOfAny(' ', '\t', '"');
        if (cut < 0)
        {
            throw new InvalidDataException("A record has only a principal.");
        }

        if (line[cut] == '"')
        {
            var close = line[(cut + 1)..].IndexOf('"');
            if (close < 0)
            {
                throw new InvalidDataException("A principal quote is open.");
            }

            cut += close + 2;
            if (cut >= line.Length || line[cut] is not (' ' or '\t'))
            {
                throw new InvalidDataException("A principal has no boundary.");
            }
        }

        return line[cut..].TrimStart(Separators);
    }

    /// <summary>Removes and returns the next field. Quoted separators and escaped quotes stay inside it.</summary>
    /// <exception cref="InvalidDataException">A quote is open.</exception>
    internal static string Take(ref ReadOnlySpan<char> input, string separators)
    {
        var quoted = false;
        for (var index = 0; index < input.Length; index++)
        {
            var value = input[index];
            if (value == '\\' && index + 1 < input.Length && input[index + 1] == '"')
            {
                index++;
                continue;
            }

            if (value == '"')
            {
                quoted = !quoted;
            }

            if (quoted || !separators.Contains(value, StringComparison.Ordinal))
            {
                continue;
            }

            var token = input[..index].ToString();
            input = input[(index + 1)..].TrimStart(separators);
            return token;
        }

        if (quoted)
        {
            throw new InvalidDataException("A quote is open.");
        }

        var last = input.ToString();
        input = [];
        return last;
    }
}
