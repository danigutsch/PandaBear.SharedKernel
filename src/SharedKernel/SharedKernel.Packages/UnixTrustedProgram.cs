using System.Runtime.Versioning;
using SharedKernel.IO;
using SharedKernel.Workstation;

namespace SharedKernel.Packages;

/// <summary>
/// Requires that only the running account or root can change a program, under the rule of <see cref="TrustedStatus"/>: the file, every link to it,
/// and every directory above them. The group may write to the directories of the Homebrew prefix that the account owns, because Homebrew sets
/// them up so. The file and the links there must belong to the running account itself, so a member of the group can put only something of the account in their place.
/// The check is by path at one moment, so it is made directly before each start.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal static class UnixTrustedProgram
{
    private const int MaxLinks = 40;

    /// <summary>Checks the program that a path names. Links are followed.</summary>
    /// <param name="path">The absolute path.</param>
    /// <param name="homebrewPrefix">The Homebrew prefix that the account owns, or <see langword="null"/>.</param>
    /// <exception cref="InvalidOperationException">Another account can change what starts, or the path leads to no regular file. The message continues a sentence about the program.</exception>
    /// <exception cref="FileNotFoundException">The program does not exist.</exception>
    /// <exception cref="IOException">The status of a part of the path cannot be read.</exception>
    public static void Require(string path, string? homebrewPrefix)
    {
        for (var count = 0; count <= MaxLinks; count++)
        {
            if (FirstLink(path) is not { } link)
            {
                var status = UnixFileStatus.ReadPath(path);
                if (status.Type != UnixFileType.RegularFile)
                {
                    throw new InvalidOperationException($"{path} is not a regular file.");
                }

                RequireEntry(path, status, ownsEntry: false, homebrewPrefix);
                RequireDirectories(path, status, homebrewPrefix);
                return;
            }

            // WHY: Whoever can exchange a link decides what starts.
            var linkStatus = UnixFileStatus.ReadPath(link);
            RequireEntry(link, linkStatus, ownsEntry: false, homebrewPrefix);
            RequireDirectories(link, linkStatus, homebrewPrefix);
            path = Follow(path, link);
        }

        throw new InvalidOperationException("its path holds more than 40 links.");
    }

    /// <summary>Decides whether no other account can change one part of the path of a program.</summary>
    /// <param name="type">What it is.</param>
    /// <param name="isOwned">Whether it belongs to the running account.</param>
    /// <param name="owner">The number of the account that owns it.</param>
    /// <param name="mode">Its permissions. Those of a link have no meaning.</param>
    /// <param name="ownsEntry">Whether the running account owns the entry below a directory, for which a sticky directory is enough.</param>
    /// <param name="isInHomebrew">Whether it is in the Homebrew prefix of the running account.</param>
    public static bool IsTrusted(UnixFileType type, bool isOwned, uint owner, UnixFileMode mode, bool ownsEntry, bool isInHomebrew)
    {
        const uint root = 0;
        return type switch
        {
            UnixFileType.Directory => TrustedStatus.IsTrustedAncestor(isOwned || owner == root, isInHomebrew ? mode & ~UnixFileMode.GroupWrite : mode, ownsEntry),
            UnixFileType.SymbolicLink => isOwned || (owner == root && !isInHomebrew),
            _ => TrustedStatus.IsTrustedAncestor(isOwned || (owner == root && !isInHomebrew), mode, ownsRoot: false),
        };
    }

    private static string Follow(string path, string link)
    {
        var target = new FileInfo(link).LinkTarget ?? throw new InvalidOperationException("a link on its path changed during the check.");

        // WHY: The kernel follows a link before it applies "..", so such a target can name another file than its text says.
        return target.Split('/').SkipWhile(static part => part == "..").Contains("..")
            ? throw new InvalidOperationException("its path leads through a link whose target has '..' after a name.")
            : Path.GetFullPath(target + path[link.Length..], Path.GetDirectoryName(link)!);
    }

    private static string? FirstLink(string path)
    {
        for (var end = 1; end <= path.Length; end++)
        {
            if ((end == path.Length || path[end] == '/') && UnixFileStatus.ReadPath(path[..end]).Type == UnixFileType.SymbolicLink)
            {
                return path[..end];
            }
        }

        return null;
    }

    private static void RequireDirectories(string path, UnixFileStatus entry, string? homebrewPrefix)
    {
        for (var directory = Path.GetDirectoryName(path); directory is not null; directory = Path.GetDirectoryName(directory))
        {
            RequireEntry(directory, UnixFileStatus.ReadPath(directory), entry.IsOwnedByCurrentUser, homebrewPrefix);
        }
    }

    private static void RequireEntry(string path, UnixFileStatus status, bool ownsEntry, string? homebrewPrefix)
    {
        var isInHomebrew = PackagePrograms.IsWithin(path, homebrewPrefix);
        if (!IsTrusted(status.Type, status.IsOwnedByCurrentUser, status.Owner, status.SharedMode, ownsEntry, isInHomebrew))
        {
            var owner = isInHomebrew && status.Type != UnixFileType.Directory ? "the running account" : "the running account or root";
            var permissions = status.Type == UnixFileType.SymbolicLink ? "." : ", and neither its group nor others may write to it.";
            throw new InvalidOperationException($"{path} must belong to {owner}{permissions}");
        }
    }
}
