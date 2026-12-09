namespace SharedKernel.ConfigurationFiles.Yaml;

/// <summary>Reads local tag and anchor declarations without resolving or constructing any value.</summary>
internal static class YamlProperties
{
    /// <summary>Reads properties preceding a node and stops at its content.</summary>
    /// <exception cref="FormatException">The YAML syntax is invalid.</exception>
    internal static (string? Tag, string? Anchor) Read(string source, ref int offset)
    {
        string? tag = null;
        string? anchor = null;
        while (offset < source.Length && source[offset] is '!' or '&')
        {
            var start = offset++;
            while (offset < source.Length && !char.IsWhiteSpace(source[offset]) && source[offset] is not (',' or '[' or ']' or '{' or '}'))
            {
                offset++;
            }

            var isTag = source[start] == '!';
            if (offset == start + 1 || (isTag ? tag : anchor) is not null)
            {
                throw new FormatException("Invalid YAML node property.");
            }

            if (isTag)
            {
                tag = source[start..offset];
            }
            else
            {
                anchor = source[(start + 1)..offset];
            }

            while (offset < source.Length && source[offset] is ' ' or '\t')
            {
                offset++;
            }
        }

        return (tag, anchor);
    }
}
