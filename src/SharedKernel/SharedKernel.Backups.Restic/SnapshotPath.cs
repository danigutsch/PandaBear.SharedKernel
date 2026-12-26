using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>The spelling of paths in the tree of a restic snapshot.</summary>
internal static class SnapshotPath
{
    /// <summary>Returns the path as restic spells it in the tree: the content of a Windows drive is below <c>/C</c>.</summary>
    public static string Tree(string source) =>
        source.Length > 2 && char.IsAsciiLetter(source[0]) && source[1] == ':' && source[2] is '\\' or '/'
            ? "/" + char.ToUpperInvariant(source[0]) + source[2..].Replace('\\', '/')
            : source;

    /// <summary>Returns the tree path of a directory, or <see langword="null"/> when it is not absolute or restic could read it as a pattern.</summary>
    public static string? Archive(string source)
    {
        var path = Tree(source);
        return path.Length > 1 && path[0] == '/' && path.AsSpan().IndexOfAny("*?\\:") < 0 && RepositoryPath.IsValid(path[1..]) ? path : null;
    }
}
