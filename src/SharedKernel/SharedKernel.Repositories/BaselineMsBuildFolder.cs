using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>
/// The entry-file profiles: a <c>Directory.Build.props</c> and a <c>Directory.Build.targets</c> that import the file of
/// the same name above them and then every <c>.props</c> or <c>.targets</c> file of the <c>msbuild</c> folder beside
/// them, in file name order. Shared settings and a repository's own settings are files of that folder.
/// </summary>
internal static class BaselineMsBuildFolder
{
    /// <summary>The folder beside an entry file whose files it imports.</summary>
    public const string FolderName = "msbuild";

    /// <summary>The profile of the entry file for <c>.props</c> files.</summary>
    public const string PropsProfile = "msbuild-entry-props";

    /// <summary>The profile of the entry file for <c>.targets</c> files.</summary>
    public const string TargetsProfile = "msbuild-entry-targets";

    /// <summary>The file name that MSBuild finds for properties.</summary>
    public const string PropsName = "Directory.Build.props";

    /// <summary>The file name that MSBuild finds for targets.</summary>
    public const string TargetsName = "Directory.Build.targets";

    /// <summary>Returns the content of the entry file called <paramref name="fileName"/>.</summary>
    public static string EntryFile(string fileName)
    {
        var above = $"$([MSBuild]::GetPathOfFileAbove('{fileName}', '$(MSBuildThisFileDirectory)../'))";
        return $"""
            <Project>
              <Import Project="{above}" Condition="'' != {above}" />
              <Import Project="$(MSBuildThisFileDirectory){FolderName}/*{Path.GetExtension(fileName)}" />
            </Project>
            """;
    }

    /// <summary>Returns the file name that the profile named <paramref name="profile"/> must be written to, or <see langword="null"/> for another profile.</summary>
    public static string? RequiredFileName(string? profile) => profile switch
    {
        PropsProfile => PropsName,
        TargetsProfile => TargetsName,
        _ => null,
    };

    /// <summary>
    /// Finds what lies in the folder of each managed entry file without being imported: a file with another extension
    /// and a directory. Each is returned with its repository-relative path and the reason, in path order.
    /// </summary>
    public static IReadOnlyList<(string Path, string Reason)> FindUnimported(string root, BaselineConfiguration baseline)
    {
        List<(string Path, string Reason)> unimported = [];
        var entryFiles = (baseline.Files ?? [])
            .Where(static file => RequiredFileName(file.Profile) is not null)
            .GroupBy(static file => DirectoryOf(file.Path), StringComparer.Ordinal)
            .OrderBy(static group => group.Key, StringComparer.Ordinal);
        foreach (var group in entryFiles)
        {
            var folder = group.Key.Length == 0 ? FolderName : group.Key + "/" + FolderName;
            var fullPath = RepositoryPath.Parse(folder).ResolveUnder(root);
            if (!Directory.Exists(fullPath))
            {
                continue;
            }

            var extensions = group.Select(static file => Path.GetExtension(RequiredFileName(file.Profile)!)).Order(StringComparer.Ordinal).ToArray();
            var reason = extensions.Length == 1
                ? $"is not imported; the entry file imports only the {extensions[0]} files directly in {folder}."
                : $"is not imported; the entry files import only the {extensions[0]} and {extensions[1]} files directly in {folder}.";
            unimported.AddRange(Directory.EnumerateFileSystemEntries(fullPath)
                .Where(entry => Directory.Exists(entry) || !extensions.Contains(Path.GetExtension(entry), StringComparer.Ordinal))
                .Select(static entry => Path.GetFileName(entry))
                .Order(StringComparer.Ordinal)
                .Select(name => (folder + "/" + name, reason)));
        }

        return unimported;
    }

    private static string DirectoryOf(string path)
    {
        var separator = path.LastIndexOf('/', StringComparison.Ordinal);
        return separator < 0 ? string.Empty : path[..separator];
    }
}
