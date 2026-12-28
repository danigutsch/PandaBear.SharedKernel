using System.Diagnostics.CodeAnalysis;

namespace SharedKernel.PostgreSql;

/// <summary>
/// Makes any .NET string storable in a PostgreSQL character value (<c>text</c>, <c>varchar</c>, <c>char</c>) or as a string
/// inside <c>jsonb</c>. PostgreSQL refuses the NUL character (U+0000) in character data, and a UTF-16 surrogate without its
/// partner has no UTF-8 encoding. Exactly two changes are made, and nothing else is touched:
/// <list type="bullet">
/// <item><description>every NUL (U+0000) is removed;</description></item>
/// <item><description>every lone surrogate, a high surrogate (U+D800 to U+DBFF) that no low surrogate follows or a low
/// surrogate (U+DC00 to U+DFFF) that no high surrogate precedes, is replaced with U+FFFD, the replacement
/// character.</description></item>
/// </list>
/// A high surrogate directly followed by a low surrogate is a valid pair and is kept. Other control characters,
/// noncharacters and unassigned code points are kept: PostgreSQL stores them. Pairs are read before NUL is removed, so a
/// high and a low surrogate with a NUL between them are two lone surrogates and both are replaced.
/// </summary>
public static class PostgreSqlText
{
    private const char Nul = '\0';
    private const char Replacement = '\uFFFD';

    /// <summary>
    /// Reports whether PostgreSQL can store <paramref name="value"/> unchanged: it holds no NUL (U+0000) and no lone
    /// surrogate.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns><see langword="true"/> when <see cref="ToStorable"/> would change nothing; otherwise, <see langword="false"/>.</returns>
    public static bool IsStorable(ReadOnlySpan<char> value) => IndexOfUnstorable(value) < 0;

    /// <summary>
    /// Returns <paramref name="value"/> with every NUL (U+0000) removed and every lone surrogate replaced with U+FFFD.
    /// When nothing changes, the same instance is returned and nothing is allocated.
    /// </summary>
    /// <param name="value">The text, or <see langword="null"/>.</param>
    /// <returns>The storable text; <see langword="null"/> when <paramref name="value"/> is <see langword="null"/>.</returns>
    [return: NotNullIfNotNull(nameof(value))]
    public static string? ToStorable(string? value)
    {
        if (value is null || IndexOfUnstorable(value) < 0)
        {
            return value;
        }

        return string.Create(value.Length - value.AsSpan().Count(Nul), value, static (destination, source) => Write(source, destination));
    }

    /// <summary>
    /// Writes <paramref name="source"/> to <paramref name="destination"/> with every NUL (U+0000) removed and every lone
    /// surrogate replaced with U+FFFD, without allocating. The result is never longer than <paramref name="source"/>: it
    /// is shorter by one character for each NUL. <paramref name="destination"/> may be the same buffer as
    /// <paramref name="source"/>, which cleans it in place.
    /// </summary>
    /// <param name="source">The text.</param>
    /// <param name="destination">The buffer that receives the storable text.</param>
    /// <param name="charsWritten">The number of characters written; zero when the method returns <see langword="false"/>.</param>
    /// <returns>
    /// <see langword="true"/> when <paramref name="destination"/> holds the whole result; <see langword="false"/> when it is
    /// too small, in which case nothing is written.
    /// </returns>
    public static bool TryWriteStorable(ReadOnlySpan<char> source, Span<char> destination, out int charsWritten)
    {
        if (destination.Length < source.Length - source.Count(Nul))
        {
            charsWritten = 0;
            return false;
        }

        charsWritten = Write(source, destination);
        return true;
    }

    private static int IndexOfUnstorable(ReadOnlySpan<char> value)
    {
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (character == Nul)
            {
                return index;
            }

            if (!char.IsSurrogate(character))
            {
                continue;
            }

            if (!IsPairAt(value, index))
            {
                return index;
            }

            index++;
        }

        return -1;
    }

    private static int Write(ReadOnlySpan<char> source, Span<char> destination)
    {
        var written = 0;
        var pendingHigh = false;
        foreach (var character in source)
        {
            var completesPair = pendingHigh && char.IsLowSurrogate(character);
            if (pendingHigh && !completesPair)
            {
                destination[written - 1] = Replacement;
            }

            pendingHigh = char.IsHighSurrogate(character);
            if (character != Nul)
            {
                destination[written++] = char.IsLowSurrogate(character) && !completesPair ? Replacement : character;
            }
        }

        if (pendingHigh)
        {
            destination[written - 1] = Replacement;
        }

        return written;
    }

    private static bool IsPairAt(ReadOnlySpan<char> value, int index) =>
        char.IsHighSurrogate(value[index]) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]);
}
