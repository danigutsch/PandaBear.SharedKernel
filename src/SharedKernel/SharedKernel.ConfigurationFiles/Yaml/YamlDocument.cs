namespace SharedKernel.ConfigurationFiles.Yaml;

/// <summary>Reads one bounded site configuration document without resolving tags, aliases or scalar types.</summary>
public static class YamlDocument
{
    /// <summary>Resolves earlier aliases to their immutable declaration nodes and original source offsets.</summary>
    /// <param name="root">The syntax tree returned by <see cref="Read"/>.</param>
    /// <param name="maximumDepth">Maximum depth of the resolved values, from one to 128.</param>
    /// <returns>Resolved values with ordered mapping entries, original scalar text and explicit tags.</returns>
    /// <remarks>Mapping keys, including merge keys, retain their literal syntax. Shared alias targets count on every use
    /// toward a limit of 1,048,576 combined nodes and UTF-16 code units of scalar text, tags and anchor names.</remarks>
    /// <exception cref="ArgumentNullException">The root is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The depth is outside its supported range.</exception>
    /// <exception cref="FormatException">An alias refers to an incomplete target or the resolved data exceeds its bounds.</exception>
    public static YamlValue ResolveAliases(YamlValue root, int maximumDepth = 32)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumDepth, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumDepth, 128);
        return new YamlAliasResolver(maximumDepth).Resolve(root);
    }

    /// <summary>Parses the site's block and flow syntax while retaining original source offsets.</summary>
    /// <param name="source">A YAML document of at most one mebibyte of UTF-16 code units.</param>
    /// <param name="maximumDepth">Maximum nesting depth, from one to 128.</param>
    /// <returns>The root value.</returns>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The depth is outside its supported range.</exception>
    /// <exception cref="FormatException">The input is oversized, ambiguous or outside the supported syntax.</exception>
    public static YamlValue Read(string source, int maximumDepth = 32)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumDepth, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumDepth, 128);
        if (source.Length > 1_048_576)
        {
            throw new FormatException("The YAML document exceeds the size limit.");
        }

        ValidateCharacters(source);
        return new YamlBlockReader(source, maximumDepth).Read();
    }

    private static void ValidateCharacters(string source)
    {
        for (var index = 0; index < source.Length; index++)
        {
            var value = source[index];
            if (char.IsSurrogate(value))
            {
                if (!char.IsSurrogatePair(source, index))
                {
                    throw new FormatException("Invalid Unicode in YAML text.");
                }

                index++;
            }
            else if ((char.IsControl(value) && value is not ('\n' or '\r' or '\t')) || value is '\uFFFE' or '\uFFFF' or '\u2028' or '\u2029')
            {
                throw new FormatException("Unsupported control character or line separator in YAML text.");
            }
        }
    }
}
