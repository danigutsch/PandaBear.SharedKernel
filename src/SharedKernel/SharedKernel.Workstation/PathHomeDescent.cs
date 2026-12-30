using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Goes down from the home directory by path, for a system without the open directories of Linux. It checks each directory, but another
/// program of the same account could exchange one between the check and the use.
/// </summary>
internal static class PathHomeDescent
{
    /// <summary>Finds the place of the entry, or returns <see langword="null"/> when a directory on the way does not exist.</summary>
    public static HomeLocation? Find(HomeDescent descent) => Descend(descent, static _ => false);

    /// <summary>Creates the missing directories.</summary>
    public static HomeLocation Create(HomeDescent descent) => Descend(descent, static directory =>
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(directory);
        }
        else
        {
            Directory.CreateDirectory(directory, HomeFileModes.OwnerOnlyDirectory);
        }

        return true;
    })!;

    private static HomeLocation? Descend(HomeDescent descent, Func<string, bool> tryCreate)
    {
        // WHY: The status of a link with a separator after it is the one of its directory, and the path that is returned
        // must name the directories that were checked.
        var current = HomeDescent.Normalize(descent.Home);
        var path = descent.IsLink ? PathOfLink(descent, current) : descent.Target.ResolveUnder(current);
        Require(descent, current);
        foreach (var name in descent.Directories)
        {
            current = Path.Join(current, name);
            if (!Path.Exists(current) && !tryCreate(current))
            {
                return null;
            }

            Require(descent, current);
        }

        return new HomeLocation(path);
    }

    /// <summary>Returns the path of an entry that may be a link, after it refused a link on the way to it.</summary>
    private static string PathOfLink(HomeDescent descent, string home)
    {
        var directories = string.Join('/', descent.Directories);
        return Path.Combine(directories.Length == 0 ? home : RepositoryPath.Parse(directories).ResolveUnder(home), descent.Name);
    }

    private static void Require(HomeDescent descent, string directory)
    {
        if (!Directory.Exists(directory))
        {
            throw NotADirectory(directory);
        }

        if (!OperatingSystem.IsWindows())
        {
            // WHY: Directory.Exists follows links, and the owner and the mode of a link say nothing about the directory behind it.
            var status = UnixFileStatus.ReadPath(directory);
            if (status.Type != UnixFileType.Directory)
            {
                throw NotADirectory(directory);
            }

            descent.Require(status, directory);
        }
    }

    private static IOException NotADirectory(string directory) => new($"{directory} is not a directory.");
}
