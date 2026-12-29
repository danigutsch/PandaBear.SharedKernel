using System.Globalization;

namespace SharedKernel.Backups.Restic;

/// <summary>The checks that the declarations share. A problem starts with the property that it is about.</summary>
internal static class BackupRules
{
    private const string PunctuationOfSegments = "-_.";

    /// <summary>Reports whether a value is a name of 1 to 128 ASCII letters, digits, and <c>-_.</c>, and not a dot directory.</summary>
    public static bool IsSegment(string? value) => value is { Length: > 0 and <= 128 } and not ("." or "..")
        && value.All(static character => char.IsAsciiLetterOrDigit(character) || PunctuationOfSegments.Contains(character, StringComparison.Ordinal));

    /// <summary>Reports whether a value is one line of visible text of a limited length.</summary>
    public static bool IsText(string? value, int limit) => !string.IsNullOrWhiteSpace(value) && value.Length <= limit && !value.Any(char.IsControl);

    /// <summary>Reports whether a value is a SHA-256 in hexadecimal digits.</summary>
    public static bool IsSha256(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);

    /// <summary>Reports whether a value is an absolute path, or a path below the home directory that starts with <c>~/</c>.</summary>
    public static bool IsHomePath(string? value) => IsText(value, 4096)
        && (value == "~" || value![0] == '/' || value.StartsWith("~/", StringComparison.Ordinal))
        && !value.Split('/').Any(static part => part is "." or "..");

    /// <summary>Reports whether a value is a path of <see cref="IsHomePath"/> that restic cannot read as a pattern.</summary>
    public static bool IsHomeEntry(string? value) => IsHomePath(value) && SnapshotPath.Archive(ResolveHome(value!, "/home")) is not null;

    /// <summary>Reports whether a value is an absolute Linux path without the characters of a pattern or of a variable.</summary>
    public static bool IsLinuxPath(string? value) => IsHomeEntry(value) && value![0] == '/' && value.AsSpan().IndexOfAny('[', '$') < 0;

    /// <summary>Returns a path of <see cref="IsHomePath"/> with the home directory in place of <c>~</c>.</summary>
    public static string ResolveHome(string path, string home) =>
        path == "~" ? home : path.StartsWith("~/", StringComparison.Ordinal) ? $"{home.TrimEnd('/')}/{path[2..]}" : path;

    /// <summary>
    /// Returns the HTTPS address of a restic REST server, or <see langword="null"/> when the text has white space, an escape, a query, a
    /// fragment, a dot segment, user information, or a path of other characters than those of <see cref="IsSegment"/>.
    /// </summary>
    public static Uri? Endpoint(string? text) =>
        text is not null
        && !text.Any(char.IsWhiteSpace)
        && text.AsSpan().IndexOfAny("%\\?#@") < 0
        && !text.Split('/').Any(static part => part is "." or "..")
        && Uri.TryCreate(text, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.UserInfo.Length == 0
        && uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).All(IsSegment)
            ? uri
            : null;

    /// <summary>Reports whether two addresses of <see cref="Endpoint"/> are the same. A <c>/</c> at the end makes no difference.</summary>
    public static bool IsSameEndpoint(Uri first, Uri second) =>
        string.Equals(first.AbsoluteUri.TrimEnd('/'), second.AbsoluteUri.TrimEnd('/'), StringComparison.Ordinal);

    /// <summary>Returns the problem of the proofs of a declaration, or <see langword="null"/>.</summary>
    public static string? ProofsProblem(IReadOnlyList<RestoreProofDeclaration>? proofs)
    {
        HashSet<string> paths = new(StringComparer.Ordinal);
        return FirstProblem("proofs", proofs, proof => proof.Problem ?? (paths.Add(proof.Path) ? null : "path is declared more than once."));
    }

    /// <summary>Returns the problem of the first text that is not one line, or <see langword="null"/>.</summary>
    public static string? TextsProblem(string section, IReadOnlyList<string>? texts) =>
        FirstProblem(section, texts, static text => IsText(text, 1024) ? null : "must be one line of text.", " ");

    /// <summary>Returns the first problem of the items of a list with its position, or <see langword="null"/>.</summary>
    /// <param name="section">The property with the list.</param>
    /// <param name="items">The list, or <see langword="null"/>.</param>
    /// <param name="problemOf">Returns the problem of an item, or <see langword="null"/>.</param>
    /// <param name="separator">What is between the position and the problem.</param>
    public static string? FirstProblem<T>(string section, IReadOnlyList<T>? items, Func<T, string?> problemOf, string separator = ".")
        where T : class
    {
        foreach (var (index, item) in (items ?? []).Index())
        {
            // WHY: JSON can hold null entries in spite of the type.
            if (((T?)item is null ? "value must not be null." : problemOf(item)) is { } problem)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{section}[{index}]{separator}{problem}");
            }
        }

        return null;
    }
}
