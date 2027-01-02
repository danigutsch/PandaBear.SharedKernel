namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Reads the settings of one section of an <c>.editorconfig</c>.</summary>
internal static class EditorConfigSection
{
    /// <summary>Returns the settings of the first section with the header, without comments and blank lines.</summary>
    public static string[] Read(IEnumerable<string> lines, string header) =>
    [
        .. lines.SkipWhile(line => line != header)
            .Skip(1)
            .TakeWhile(static line => line.Length == 0 || line[0] != '[')
            .Where(static line => line.Length > 0 && line[0] != '#'),
    ];
}
