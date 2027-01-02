using System.Text;
using System.Text.RegularExpressions;

namespace SharedKernel.CI;

/// <summary>Tells the versions in <c>Directory.Packages.props</c> that belong to one candidate from those of another that has the same version.</summary>
internal static partial class PinnedPropertyVersions
{
    /// <summary>
    /// Returns the <paramref name="places"/> that do not set the version of a package of <paramref name="others"/>: neither
    /// on its item, nor in a property that only such items use.
    /// </summary>
    /// <exception cref="InvalidOperationException">One property sets the version of packages of both.</exception>
    public static List<int> Except(byte[] content, List<int> places, PackageOwners others)
    {
        if (others.IsEmpty)
        {
            return places;
        }

        // WHY: Latin-1 maps each byte to one character, so an index in the text is a place in the content.
        var text = Encoding.Latin1.GetString(content);
        var items = PackageItem().Matches(text);
        return [.. places.Where(place => !BelongsToOthers(text, items, place, others))];
    }

    private static bool BelongsToOthers(string text, MatchCollection items, int place, PackageOwners others)
    {
        if (items.FirstOrDefault(item => item.Index <= place && place < item.Index + item.Length) is { } item)
        {
            return IsOfOthers(item, others);
        }

        if (PropertyStart().Match(text[..place]) is not { Success: true } property)
        {
            return false;
        }

        var name = property.Groups["name"].Value;
        var users = items.Where(user => user.Value.Contains("$(" + name + ")", StringComparison.OrdinalIgnoreCase)).ToArray();
        var ofOthers = users.Count(user => IsOfOthers(user, others));
        return ofOthers == 0 || ofOthers == users.Length
            ? ofOthers > 0
            : throw new InvalidOperationException(
                $"The property {name} in Directory.Packages.props sets the version of packages of more than one candidate. Give each candidate its own property.");
    }

    private static bool IsOfOthers(Match item, PackageOwners others) => others.Contains(item.Groups["id"].Value.Trim());

    [GeneratedRegex(
        """<(?<item>PackageVersion|GlobalPackageReference)\s(?:[^>"']|"[^"]*"|'[^']*')*?\b(?:Include|Update)\s*=\s*["'](?<id>[^"']*)["'](?:[^>"']|"[^"]*"|'[^']*')*(?:(?<=/)>|>.*?</\k<item>\s*>)""",
        RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.ExplicitCapture,
        matchTimeoutMilliseconds: 5000)]
    private static partial Regex PackageItem();

    [GeneratedRegex(@"<(?<name>[^\s<>/!?]+)(?:\s[^<>]*)?>\s*\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.RightToLeft, matchTimeoutMilliseconds: 5000)]
    private static partial Regex PropertyStart();
}
