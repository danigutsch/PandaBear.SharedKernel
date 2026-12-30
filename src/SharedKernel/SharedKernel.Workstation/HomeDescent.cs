using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>The way from the home directory to an entry below it.</summary>
/// <param name="Home">The home directory.</param>
/// <param name="Target">The entry.</param>
/// <param name="AllowsGroupWrite">
/// Whether the group may write to the directories on the way even when it has other members. Files that decide who can log in or which server is
/// trusted do not allow it.
/// </param>
internal sealed record HomeDescent(string Home, RepositoryPath Target, bool AllowsGroupWrite)
{
    /// <summary>Gets whether the entry itself may be a symbolic link. A directory on the way never may.</summary>
    public bool IsLink { get; init; }

    /// <summary>Returns a home directory as an absolute path without a trailing separator.</summary>
    /// <exception cref="ArgumentException">The path is not absolute.</exception>
    public static string Normalize(string home)
    {
        ArgumentNullException.ThrowIfNull(home);
        return Path.IsPathFullyQualified(home)
            ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(home))
            : throw new ArgumentException("The home directory must be an absolute path.", nameof(home));
    }

    /// <summary>Gets the names of the directories between the home directory and the entry.</summary>
    public string[] Directories => Target.Value.Split('/')[..^1];

    /// <summary>Gets the name of the entry in its directory.</summary>
    public string Name => Target.Value[(Target.Value.LastIndexOf('/', StringComparison.Ordinal) + 1)..];

    /// <summary>Checks who can change a directory on the way.</summary>
    /// <exception cref="InvalidOperationException">Another account can.</exception>
    public void Require(UnixFileStatus directory, string name)
    {
        if (!OperatingSystem.IsWindows())
        {
            var refused = AllowsGroupWrite ? UnixFileMode.OtherWrite : HomeFileModes.WritableByOthers;
            if (!directory.IsOwnedByCurrentUser || (directory.SharedMode & refused) != 0)
            {
                throw new InvalidOperationException($"The directory {name} must belong to the account that runs the command, and no other account may write to it.");
            }
        }
    }
}
