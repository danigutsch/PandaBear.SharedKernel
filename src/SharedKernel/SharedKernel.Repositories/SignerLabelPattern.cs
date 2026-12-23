namespace SharedKernel.Repositories;

/// <summary>A comment pattern with one <c>{name}</c> placeholder, such as <c>agents@{name}</c>.</summary>
internal sealed class SignerLabelPattern
{
    private const string Placeholder = "{name}";
    private readonly string _prefix;
    private readonly string _suffix;

    private SignerLabelPattern(string text, int index)
    {
        Text = text;
        _prefix = text[..index];
        _suffix = text[(index + Placeholder.Length)..];
    }

    /// <summary>The pattern as supplied.</summary>
    internal string Text { get; }

    /// <summary>Parses a pattern that holds <c>{name}</c> exactly once.</summary>
    /// <returns>Whether the pattern holds one placeholder.</returns>
    internal static bool TryParse(string text, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out SignerLabelPattern? pattern)
    {
        var index = text.IndexOf(Placeholder, StringComparison.Ordinal);
        var valid = index >= 0 && text.IndexOf(Placeholder, index + 1, StringComparison.Ordinal) < 0;
        pattern = valid ? new SignerLabelPattern(text, index) : null;
        return valid;
    }

    /// <summary>Returns the name the comment holds, or <see langword="null"/> when the comment does not follow the pattern.</summary>
    internal string? Match(string comment)
    {
        var fits = comment.Length > _prefix.Length + _suffix.Length
            && comment.StartsWith(_prefix, StringComparison.Ordinal)
            && comment.EndsWith(_suffix, StringComparison.Ordinal);
        var name = fits ? comment[_prefix.Length..^_suffix.Length] : string.Empty;
        return name.Length == 0 || name.Any(char.IsWhiteSpace) ? null : name;
    }
}
