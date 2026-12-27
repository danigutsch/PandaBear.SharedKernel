using System.Globalization;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// The checks that the declarations share. A problem starts with the property that it is about, so a configuration error can put the
/// path of the section before it.
/// </summary>
internal static class DeclarationRules
{
    private const int MaxRevisionLength = 128;

    /// <summary>Throws when a declaration has a problem.</summary>
    /// <exception cref="ArgumentException"><paramref name="problem"/> is not <see langword="null"/>.</exception>
    public static void ThrowIfInvalid(string? problem, string parameterName)
    {
        if (problem is not null)
        {
            throw new ArgumentException(problem, parameterName);
        }
    }

    /// <summary>Returns the problem of the first entry that is not valid or is repeated, or <see langword="null"/>.</summary>
    /// <param name="values">The entries. JSON can hold <see langword="null"/> entries in spite of the type.</param>
    /// <param name="property">The JSON name of the property.</param>
    /// <param name="expected">What an entry must be.</param>
    /// <param name="isValid">Checks one entry.</param>
    public static string? Entries(IReadOnlyList<string?> values, string property, string expected, Func<string, bool> isValid)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        for (var index = 0; index < values.Count; index++)
        {
            if (values[index] is not { } value || !isValid(value))
            {
                return string.Create(CultureInfo.InvariantCulture, $"{property}[{index}] must be {expected}.");
            }

            if (!seen.Add(value))
            {
                return $"{property} lists {value} more than once.";
            }
        }

        return null;
    }

    /// <summary>Returns why the revision of a decrypted document is invalid, or <see langword="null"/>. No revision is valid.</summary>
    public static string? RevisionProblem(string? revision) =>
        revision is null || (revision.Length <= MaxRevisionLength && IsName(revision, "._-")) ? null : "The revision must have 1 to 128 letters, digits, ., _, and -, and not start with -.";

    /// <summary>Reports whether a value is visible text without control characters.</summary>
    public static bool IsText(string? value) => !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);

    /// <summary>Reports whether a value is a relative path with <c>/</c> separators that cannot leave its directory.</summary>
    public static bool IsRelativePath(string? value) => IsText(value) && RepositoryPath.IsValid(value);

    /// <summary>Reports whether a value is a name that no program can read as an option or a pattern.</summary>
    /// <param name="value">The value.</param>
    /// <param name="punctuation">The characters that are allowed besides ASCII letters and digits.</param>
    public static bool IsName(string value, string punctuation) =>
        value.Length > 0
        && value[0] != '-'
        && value.All(character => char.IsAsciiLetterOrDigit(character) || punctuation.Contains(character, StringComparison.Ordinal));

    /// <summary>
    /// Reports whether a value is the absolute path of a program, either on this host or on Windows, so a declaration for Windows can
    /// be checked anywhere.
    /// </summary>
    public static bool IsAbsolutePath(string? value) =>
        IsText(value) && (Path.IsPathFullyQualified(value!) || (value!.Length > 3 && char.IsAsciiLetter(value[0]) && value[1] == ':' && value[2] is '\\' or '/'));

    /// <summary>Reports whether a value is a port, or two ports in ascending order with <paramref name="separator"/> between them.</summary>
    public static bool IsPortRange(string value, char separator)
    {
        var ports = value.Split(separator);
        return ports.Length switch
        {
            1 => Port(ports[0]) is not null,
            2 => Port(ports[0]) is { } first && Port(ports[1]) is { } last && first < last,
            _ => false,
        };
    }

    private static int? Port(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is > 0 and <= 65535 && text[0] != '0' ? port : null;
}
