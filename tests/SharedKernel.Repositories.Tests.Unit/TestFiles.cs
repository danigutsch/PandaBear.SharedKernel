namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Writes files for tests.</summary>
internal static class TestFiles
{
    /// <summary>Writes a file and the directories above it.</summary>
    internal static void Write(this TemporaryDirectory directory, string path, string text)
    {
        var file = Path.Join(directory.Path, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    /// <summary>Returns the names of all files below a directory.</summary>
    internal static IReadOnlyList<string> Names(this TemporaryDirectory directory) =>
    [
        .. Directory.EnumerateFiles(directory.Path, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(directory.Path, file).Replace(Path.DirectorySeparatorChar, '/')).Order(StringComparer.Ordinal),
    ];
}
