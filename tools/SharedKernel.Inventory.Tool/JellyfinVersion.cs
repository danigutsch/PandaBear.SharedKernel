using System.Globalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>Compares the dotted server versions that a Jellyfin backup manifest and a stack pin write differently.</summary>
internal static class JellyfinVersion
{
    /// <summary>Parses digits separated by single dots, or returns <see langword="null"/>.</summary>
    /// <param name="text">The version text.</param>
    internal static int[]? Parse(string text)
    {
        var parts = text.Split('.');
        var numbers = new int[parts.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            if (parts[index].Length == 0 || !parts[index].All(char.IsAsciiDigit) || !int.TryParse(parts[index], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[index]))
            {
                return null;
            }
        }

        return numbers;
    }

    /// <summary>
    /// Returns whether <paramref name="candidate"/> is newer than <paramref name="reference"/>, with both padded to the same length. Jellyfin writes a four-part <c>10.11.11.0</c> into the
    /// manifest while the image tag that a stack pins is the three-part <c>10.11.11</c>; compared as plain sequences the trailing revision would make an archive look newer than the
    /// server that wrote it.
    /// </summary>
    /// <param name="candidate">The parsed version of the archive.</param>
    /// <param name="reference">The parsed version of the deployed server.</param>
    internal static bool Newer(int[] candidate, int[] reference)
    {
        var width = Math.Max(candidate.Length, reference.Length);
        for (var index = 0; index < width; index++)
        {
            var left = index < candidate.Length ? candidate[index] : 0;
            var right = index < reference.Length ? reference[index] : 0;
            if (left != right)
            {
                return left > right;
            }
        }

        return false;
    }
}
