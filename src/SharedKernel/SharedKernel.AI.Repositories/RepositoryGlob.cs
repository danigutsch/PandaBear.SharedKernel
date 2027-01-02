using System.Diagnostics.CodeAnalysis;
using SharedKernel.IO;

namespace SharedKernel.AI.Repositories;

/// <summary>
/// Matches repository-relative paths against a pattern that a configuration file names. A pattern is a relative path with
/// <c>/</c> separators in which <c>*</c> stands for any characters of one segment, <c>?</c> for one character of a segment,
/// and a segment <c>**</c> for any number of segments: also none before another segment, and at least one at the end, so
/// <c>src/**</c> is everything below <c>src</c>. A pattern matches the whole path, and upper and lower case
/// count as the same, because they are on some machines.
/// </summary>
public static class RepositoryGlob
{
    private const string AnySegments = "**";

    /// <summary>Reports whether <paramref name="pattern"/> is a valid pattern.</summary>
    /// <param name="pattern">The text to check.</param>
    /// <returns><see langword="true"/> for a relative path whose <c>**</c> stand alone in their segments.</returns>
    public static bool IsValid([NotNullWhen(true)] string? pattern) =>
        pattern is not null
        && RepositoryPath.IsValid(pattern)
        && !pattern.Any(char.IsControl)
        && pattern.Split('/').All(static segment => segment is AnySegments || !segment.Contains(AnySegments, StringComparison.Ordinal));

    /// <summary>Returns whether <paramref name="pattern"/> matches <paramref name="path"/>.</summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="path">The path relative to the repository root, with <c>/</c> separators.</param>
    /// <returns><see langword="true"/> when the pattern matches the whole path.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="pattern"/> is not valid, or <paramref name="path"/> is absolute, has an empty, <c>.</c> or <c>..</c>
    /// segment, or has a <c>\</c> or <c>:</c>.
    /// </exception>
    public static bool IsMatch(string pattern, string path)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(path);
        if (!IsValid(pattern))
        {
            throw new ArgumentException("The pattern must be a relative path with '/' separators, without empty, '.', or '..' segments, and with '**' only as a whole segment.", nameof(pattern));
        }

        if (!RepositoryPath.IsValid(path))
        {
            throw new ArgumentException("The path must be relative to the repository root, with '/' separators and without empty, '.', or '..' segments.", nameof(path));
        }

        // WHY: A last "**" stands for what is below, so it needs a segment of its own.
        var segments = pattern.Split('/');
        return Matches(segments is [_, .., AnySegments] ? [.. segments, "*"] : segments, path.Split('/'));
    }

    // WHY: Both loops are the greedy wildcard match with one remembered restart point, so a pattern costs at most
    // its length times the length of the path, however many wildcards it has.
    private static bool Matches(string[] pattern, string[] path)
    {
        var (p, s, restartPattern, restartPath) = (0, 0, -1, -1);
        while (s < path.Length)
        {
            if (p < pattern.Length && pattern[p] is AnySegments)
            {
                (restartPattern, restartPath) = (p++, s);
            }
            else if (p < pattern.Length && SegmentMatches(pattern[p], path[s]))
            {
                p++;
                s++;
            }
            else if (restartPattern >= 0)
            {
                (p, s) = (restartPattern + 1, ++restartPath);
            }
            else
            {
                return false;
            }
        }

        return pattern.AsSpan(p).IndexOfAnyExcept(AnySegments) < 0;
    }

    private static bool SegmentMatches(ReadOnlySpan<char> pattern, ReadOnlySpan<char> text)
    {
        var (p, s, restartPattern, restartText) = (0, 0, -1, -1);
        while (s < text.Length)
        {
            if (p < pattern.Length && pattern[p] is '*')
            {
                (restartPattern, restartText) = (p++, s);
            }
            else if (p < pattern.Length && (pattern[p] is '?' || char.ToUpperInvariant(pattern[p]) == char.ToUpperInvariant(text[s])))
            {
                p++;
                s++;
            }
            else if (restartPattern >= 0)
            {
                (p, s) = (restartPattern + 1, ++restartText);
            }
            else
            {
                return false;
            }
        }

        return pattern[p..].IndexOfAnyExcept('*') < 0;
    }
}
