using System.Text;
using System.Text.Json;

namespace SharedKernel.CI;

/// <summary>Finds and replaces a pinned package version in the bytes of a file, so the file keeps its layout, line endings, and encoding.</summary>
internal static class PinnedVersionText
{
    private const string ToolPrefix = "PandaBear.SharedKernel.";

    private static readonly JsonReaderOptions ToolManifestOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>
    /// Finds the <c>version</c> string of every tool whose package ID starts with <c>PandaBear.SharedKernel.</c>, in any
    /// case, that no pin of <paramref name="others"/> provides, and that differs from <paramref name="version"/>: where its JSON token starts, quotes included, and how long it is.
    /// </summary>
    public static (List<(int Start, int Length)> Places, List<string> Tools) ToolVersions(byte[] content, string version, PackageOwners others)
    {
        var offset = content.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        var reader = new Utf8JsonReader(content.AsSpan(offset), ToolManifestOptions);
        List<(int Start, int Length)> places = [];
        List<string> tools = [];
        var tool = string.Empty;
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                continue;
            }

            switch (reader.CurrentDepth)
            {
                case 1 when reader.ValueTextEquals("tools"):
                    tool = string.Empty;
                    SkipUnlessObject(ref reader);
                    break;
                case 2:
                    tool = reader.GetString()!;
                    SkipUnlessObject(ref reader);
                    break;
                case 3 when reader.ValueTextEquals("version") && tool.StartsWith(ToolPrefix, StringComparison.OrdinalIgnoreCase) && !others.Contains(tool):
                    reader.Read();
                    if (reader.TokenType == JsonTokenType.String && !reader.ValueTextEquals(version))
                    {
                        var start = checked((int)reader.TokenStartIndex);
                        places.Add((offset + start, checked((int)reader.BytesConsumed) - start));
                        tools.Add(tool);
                    }

                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        return (places, tools);
    }

    /// <summary>Finds where <paramref name="version"/> stands in <c>Directory.Packages.props</c> for a package that no pin of <paramref name="others"/> provides.</summary>
    /// <exception cref="InvalidOperationException">One property sets the version of packages of both.</exception>
    public static List<int> PropertyVersions(byte[] content, string version, PackageOwners others) =>
        PinnedPropertyVersions.Except(content, Occurrences(content, Encoding.UTF8.GetBytes(version)), others);

    private static void SkipUnlessObject(ref Utf8JsonReader reader)
    {
        reader.Read();
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            reader.Skip();
        }
    }

    /// <summary>
    /// Finds where <paramref name="version"/> stands in <paramref name="content"/> as a whole version, so a longer version
    /// that contains it does not count: it is not preceded by a digit or <c>.</c>, and not followed by a letter, a digit,
    /// or <c>+</c>, nor by <c>.</c> or <c>-</c> and then a letter or a digit. A <c>v</c> before it and the period that
    /// ends a sentence after it leave it whole.
    /// </summary>
    public static List<int> Occurrences(ReadOnlySpan<byte> content, ReadOnlySpan<byte> version)
    {
        List<int> places = [];
        for (var position = 0; position <= content.Length - version.Length;)
        {
            var found = content[position..].IndexOf(version);
            if (found < 0)
            {
                break;
            }

            var start = position + found;
            var end = start + version.Length;
            if (!(start > 0 && (char.IsAsciiDigit((char)content[start - 1]) || content[start - 1] == (byte)'.')) && !Continues(content[end..]))
            {
                places.Add(start);
            }

            position = end;
        }

        return places;
    }

    private static bool Continues(ReadOnlySpan<byte> rest) =>
        rest.Length > 0
        && (char.IsAsciiLetterOrDigit((char)rest[0])
            || rest[0] == (byte)'+'
            || (rest[0] is (byte)'.' or (byte)'-' && rest.Length > 1 && char.IsAsciiLetterOrDigit((char)rest[1])));

    /// <summary>Returns <paramref name="content"/> with the <paramref name="length"/> bytes at each of <paramref name="places"/>, in ascending order, replaced.</summary>
    public static byte[] Splice(byte[] content, List<int> places, int length, byte[] replacement)
    {
        using var result = new MemoryStream(content.Length);
        var position = 0;
        foreach (var place in places)
        {
            result.Write(content, position, place - position);
            result.Write(replacement);
            position = place + length;
        }

        result.Write(content, position, content.Length - position);
        return result.ToArray();
    }
}
