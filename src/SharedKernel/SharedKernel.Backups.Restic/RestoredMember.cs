namespace SharedKernel.Backups.Restic;

/// <summary>Finds the declared member in the content of a restored file.</summary>
internal static class RestoredMember
{
    /// <summary>The segment that matches every member or element.</summary>
    public const string Any = "*";
    /// <summary>The first character of a segment that names an attribute of XML.</summary>
    public const char Attribute = '@';

    private const int MaxLength = 256;
    private const int MaxSegments = 16;
    private const char Separator = '/';

    /// <summary>Returns the problem of a declared member, or <see langword="null"/>.</summary>
    public static string? Problem(string member, bool isXml)
    {
        var segments = member.Split(Separator);
        if (!BackupRules.IsText(member, MaxLength) || segments.Length > MaxSegments || segments.Contains(string.Empty))
        {
            return "member must have 1 to 16 segments that are separated by /, of at most 256 characters together.";
        }

        return isXml && (Array.FindIndex(segments, static segment => segment[0] == Attribute) is >= 0 and var index && (index == 0 || index < segments.Length - 1 || segments[index] is "@" or "@*"))
            ? "member must name elements from the root of the XML, and only at the end an attribute such as @id."
            : null;
    }

    /// <summary>Returns the origin of an address that has nothing but an HTTPS origin and an optional <c>/</c>, or <see langword="null"/>.</summary>
    public static string? Origin(string? value) =>
        value is not null
        && !value.Any(static character => char.IsControl(character) || char.IsWhiteSpace(character))
        && value.AsSpan().IndexOfAny("?#%\\@") < 0
        && value.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
        && value.AsSpan("https://".Length).TrimEnd('/') is var authority && !authority.Contains('/') && value.Length <= "https://".Length + authority.Length + 1
        && Uri.TryCreate(value, UriKind.Absolute, out var uri)
            ? uri.GetLeftPart(UriPartial.Authority)
            : null;

    /// <summary>Returns the problem of the values at the declared member, or <see langword="null"/> when one of them is as declared.</summary>
    /// <param name="root">The root of the content.</param>
    /// <param name="proof">The declaration.</param>
    /// <param name="children">Returns the children of a node that a segment names, or none.</param>
    /// <param name="value">Returns the value of a node.</param>
    public static string? Problem<T>(T root, RestoreProofDeclaration proof, Func<T, string, IEnumerable<T>> children, Func<T, RestoredValue> value)
    {
        // WHY: Each segment goes one level down, so every node is visited at most once, and the search ends at the first value that fits.
        IEnumerable<T> nodes = [root];
        foreach (var segment in proof.Member!.Split(Separator))
        {
            nodes = nodes.SelectMany(node => children(node, segment));
        }

        var values = nodes.Select(value);
        if (Origin(proof.MemberOrigin) is { } origin)
        {
            return values.Any(found => Origin(found.Text) == origin) ? null : "The restored file has no address of the declared origin at the declared member.";
        }

        if (proof.MemberEquals is { } expected)
        {
            return values.Any(found => found.Text == expected) ? null : "The restored file does not have the declared text at the declared member.";
        }

        return values.Any(static found => found.IsPresent) ? null : "The restored file has no value at the declared member.";
    }
}
