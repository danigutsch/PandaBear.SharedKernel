namespace SharedKernel.Inventory.Tool;

/// <summary>One image reference found in a file, with where it is written so that a digest can be rewritten in place.</summary>
/// <param name="File">The repository-relative path of the file.</param>
/// <param name="Line">The one-based line of the reference.</param>
/// <param name="Repository">The repository as written, without tag and digest.</param>
/// <param name="Tag">The tag, or an empty string.</param>
/// <param name="Digest">The digest, or an empty string.</param>
/// <param name="Start">The offset in the file text where the written value starts, including a quote.</param>
/// <param name="End">The exclusive offset where the written value ends, including a quote.</param>
/// <param name="Quote">The quote character that surrounds the written value, or <see langword="null"/>.</param>
/// <param name="AlwaysQuote">Whether a rewritten value is quoted even when it was not.</param>
/// <param name="Lead">The text of the written value in front of the tag: the repository and a colon, or nothing when the tag stands alone.</param>
internal sealed record ImageReference(string File, int Line, string Repository, string Tag, string Digest, int Start, int End, char? Quote, bool AlwaysQuote, string Lead)
{
    /// <summary>Gets the <c>file:line repository:tag</c> text that every verdict names.</summary>
    internal string Where => $"{File}:{Line} {Repository}:{Tag}";

    /// <summary>Gets the repository and tag as one name, the unit that must carry one digest.</summary>
    internal string Name => $"{ImageName.Canonical(Repository)}:{Tag}";

    /// <summary>Returns the value that replaces the written one with <paramref name="digest"/> after the tag.</summary>
    internal string Pinned(string digest)
    {
        var value = $"{Lead}{Tag}@{digest}";
        return Quote is { } quote ? quote + value + quote : AlwaysQuote ? '"' + value + '"' : value;
    }
}
