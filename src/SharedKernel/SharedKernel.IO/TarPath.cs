namespace SharedKernel.IO;

/// <summary>Validates individual archive path components before applying GNU strip semantics.</summary>
internal static class TarPath
{
    /// <summary>Returns safe output components, omitting any leading dot-root and requested strip count.</summary>
    /// <exception cref="InvalidDataException">The archive path is unsafe or outside the required root.</exception>
    internal static string[] Parts(string path, bool isDirectory, int strip = 0, string? root = null)
    {
        var name = isDirectory && path.Length != 0 && path[^1] == '/' ? path[..^1] : path;
        var segments = name.Split('/');
        var firstName = Array.FindIndex(segments, static segment => segment != ".");
        if (firstName < 0 && isDirectory)
        {
            return [];
        }

        if (firstName < 0 || !segments.Skip(firstName).All(IsPlainName) || (root is { } top && !string.Equals(segments[firstName], top, StringComparison.Ordinal)))
        {
            throw new InvalidDataException($"Archive entry '{path}' has an unsafe path.");
        }

        var start = Math.Max(firstName, strip);
        if (segments.Length <= start)
        {
            return [];
        }

        return segments[start..];
    }

    /// <summary>Whether a single component can be used portably below the destination.</summary>
    internal static bool IsPlainName(string segment) =>
        segment.Length > 0
        && segment is not ("." or "..")
        && !segment.Any(static character => character is '\\' or ':' || char.IsControl(character));
}
