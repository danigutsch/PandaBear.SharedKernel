namespace SharedKernel.Workstation;

/// <summary>The comments around the managed block in a PowerShell profile.</summary>
/// <param name="begin">
/// The start of the comment line before the block, such as <c># BEGIN example</c>. The line ends with the digest of the block, so a change by
/// hand is noticed. With another value the block of an earlier run counts as text of the user and stays.
/// </param>
/// <param name="end">The comment line after the block, such as <c># END example</c>.</param>
/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
public sealed class PowerShellDeclaration(string begin, string end)
{
    private const int MaxMarkerLength = 200;

    /// <summary>Gets the start of the comment line before the block.</summary>
    public string Begin { get; } = begin ?? throw new ArgumentNullException(nameof(begin));

    /// <summary>Gets the comment line after the block.</summary>
    public string End { get; } = end ?? throw new ArgumentNullException(nameof(end));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !IsMarker(Begin) => $"begin must be {MarkerRule}",
        _ when !IsMarker(End) => $"end must be {MarkerRule}",
        _ when Begin.StartsWith(End, StringComparison.Ordinal) || End.StartsWith(Begin, StringComparison.Ordinal) => "end must not start like begin.",
        _ => null,
    };

    private static string MarkerRule => "a comment that starts with # and a space, has 3 to 200 printable ASCII characters, and does not end with a space.";

    private static bool IsMarker(string text) =>
        text.Length is >= 3 and <= MaxMarkerLength && text.StartsWith("# ", StringComparison.Ordinal) && text[^1] != ' ' && text.All(static character => character is >= ' ' and <= '~');
}
