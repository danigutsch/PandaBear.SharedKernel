using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Decides from the owner and the permissions whether only the running account or root can change a file or a directory. SharedKernel.Packages
/// compiles this file too, so both libraries have the same rule.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal static class TrustedStatus
{
    private const UnixFileMode WritableByOthers = UnixFileMode.GroupWrite | UnixFileMode.OtherWrite;
    private const uint Root = 0;

    /// <summary>Requires that only the running account or root can change a file or a directory.</summary>
    /// <param name="status">Its status.</param>
    /// <param name="name">Its name, for the message.</param>
    /// <param name="use">What happens with it, for the message.</param>
    /// <exception cref="InvalidOperationException">Another account can change it.</exception>
    public static void Require(UnixFileStatus status, string name, string use)
    {
        if (!HasTrustedOwner(status) || (status.SharedMode & WritableByOthers) != 0)
        {
            throw new InvalidOperationException(
                $"{use}, so {name} must belong to the running account or root, and neither its group nor others may write to it.");
        }
    }

    /// <summary>Requires that no other account can exchange a directory above the root of the repository.</summary>
    /// <param name="root">The absolute root of the repository, without links in its path.</param>
    /// <param name="ownsRoot">Whether the root belongs to the running account.</param>
    /// <param name="use">What happens with the repository, for the message.</param>
    /// <exception cref="InvalidOperationException">Another account can exchange a directory, or a link is in the path.</exception>
    /// <exception cref="IOException">A directory cannot be inspected.</exception>
    public static void RequireAncestors(string root, bool ownsRoot, string use)
    {
        for (var path = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(root)); path is not null; path = Path.GetDirectoryName(path))
        {
            var status = UnixFileStatus.ReadPath(path);
            if (status.Type != UnixFileType.Directory || !IsTrustedAncestor(HasTrustedOwner(status), status.SharedMode, ownsRoot))
            {
                throw new InvalidOperationException(
                    $"{use}, so {path} above the root must be a directory of the running account or root that no other account can write to. "
                    + "A sticky one, such as /tmp, is accepted when the root belongs to the running account.");
            }
        }
    }

    /// <summary>Reports whether no other account can exchange what is below a directory above the root.</summary>
    /// <param name="hasTrustedOwner">Whether it belongs to the running account or root.</param>
    /// <param name="mode">Its permissions.</param>
    /// <param name="ownsRoot">Whether the root of the repository belongs to the running account.</param>
    /// <remarks>
    /// In a sticky directory others can create entries, but only the owner of an entry can move it, and the directories below are checked too.
    /// </remarks>
    public static bool IsTrustedAncestor(bool hasTrustedOwner, UnixFileMode mode, bool ownsRoot) =>
        hasTrustedOwner && ((mode & WritableByOthers) == 0 || (ownsRoot && mode.HasFlag(UnixFileMode.StickyBit)));

    private static bool HasTrustedOwner(UnixFileStatus status) => status.IsOwnedByCurrentUser || status.Owner == Root;
}
