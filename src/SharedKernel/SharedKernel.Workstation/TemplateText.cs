using System.Text;
using System.Text.RegularExpressions;

namespace SharedKernel.Workstation;

/// <summary>Puts variables into a text that names them as <c>{{name}}</c>.</summary>
internal static partial class TemplateText
{
    /// <summary>The variable that is always the home directory.</summary>
    public const string Home = "home";

    /// <summary>The variable that is always the runtime directory of the account. It has no value when the account has none.</summary>
    public const string RuntimeDirectory = "runtimeDirectory";

    /// <summary>The encoding of text files, which refuses bytes that are not UTF-8.</summary>
    public static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Reports whether a text is the name of a variable.</summary>
    public static bool IsVariable(string name) => Reference.Match("{{" + name + "}}") is { Success: true } match && match.Length == name.Length + 4;

    /// <summary>Returns the text with every variable replaced. A value is inserted as it is and not searched for variables.</summary>
    /// <exception cref="InvalidOperationException">The text is not UTF-8, or names a variable that is not declared.</exception>
    public static byte[] Render(ReadOnlySpan<byte> template, IReadOnlyDictionary<string, string> variables) =>
        Utf8.GetBytes(Render(Decode(template), variables));

    /// <summary>Returns the text with every variable replaced. A value is inserted as it is and not searched for variables.</summary>
    /// <exception cref="InvalidOperationException">The text names a variable that is not declared.</exception>
    public static string Render(string template, IReadOnlyDictionary<string, string> variables) =>
        Reference.Replace(template, match =>
        {
            var name = match.Groups[1].Value;
            return variables.TryGetValue(name, out var value)
                ? value
                : throw new InvalidOperationException($"The template uses the variable {name}, which {(name == RuntimeDirectory && variables.ContainsKey(Home) ? "has no value because XDG_RUNTIME_DIR is not set" : "is not declared")}.");
        });

    /// <summary>Decodes a text file.</summary>
    /// <exception cref="InvalidOperationException">The bytes are not UTF-8.</exception>
    public static string Decode(ReadOnlySpan<byte> content)
    {
        try
        {
            return Utf8.GetString(content);
        }
        catch (DecoderFallbackException)
        {
            // WHY: The message of the decoder quotes bytes of the file.
            throw new InvalidOperationException("The file is not UTF-8 text.");
        }
    }

    [GeneratedRegex(@"\{\{([A-Za-z][A-Za-z0-9_]*)\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex Reference { get; }
}
