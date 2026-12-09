using System.Text;
using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Inventory.Tool;

/// <summary>Text in which <c>{field}</c> stands for the text of a field of a registry entry.</summary>
internal static class SecretsDocTemplate
{
    /// <summary>Checks that every brace opens or closes a placeholder that names a field.</summary>
    /// <param name="template">The text.</param>
    /// <exception cref="FormatException">A brace is unpaired or names no valid field.</exception>
    internal static string Validate(string template)
    {
        Expand(template, null);
        return template;
    }

    /// <summary>Checks a dotted field path.</summary>
    /// <param name="path">The path.</param>
    /// <exception cref="FormatException">The path is empty, too long, or has an empty segment or a character other than letters, digits, <c>_</c> and <c>-</c>.</exception>
    internal static string Path(string path)
        => path.Length <= 128 && path.Split('.').All(static name => name.Length > 0 && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            ? path : throw new FormatException("A field is a dotted path of names made of letters, digits, '_' and '-'.");

    /// <summary>Replaces each placeholder with the text of its field.</summary>
    /// <param name="template">The text.</param>
    /// <param name="entry">The entry, or <see langword="null"/> to validate the template only.</param>
    /// <exception cref="FormatException">The template is invalid, or a field is a list or a mapping.</exception>
    internal static string Expand(string template, YamlValue? entry)
    {
        var text = new StringBuilder();
        for (var index = 0; index < template.Length; index++)
        {
            if (template[index] == '}')
            {
                throw new FormatException("A closing brace needs an opening one.");
            }

            if (template[index] != '{')
            {
                text.Append(template[index]);
                continue;
            }

            var close = template.IndexOf('}', index, StringComparison.Ordinal);
            var field = close < 0 ? throw new FormatException("An opening brace needs a closing one.") : Path(template[(index + 1)..close]);
            text.Append(entry is null ? string.Empty : SecretsDocValue.Text(SecretsDocValue.Find(entry, field), field));
            index = close;
        }

        return text.ToString();
    }
}
