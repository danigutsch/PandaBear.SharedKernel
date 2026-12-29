using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SharedKernel.IO;

/// <summary>
/// Decides whether the group of an entry is the private one of the running account, which distributions with a umask of 002 give to each
/// account. The right of such a group to write gives no other account a right. Only <c>/etc/passwd</c> and <c>/etc/group</c> are read, so a
/// group that another directory service supplies counts as shared.
/// </summary>
[SupportedOSPlatform("linux")]
internal static unsafe partial class PrivateGroup
{
    private static readonly Lazy<uint?> Own = new(static () => Find(UnixStat.EffectiveUser(), Lines("/etc/passwd"), Lines("/etc/group")));

    /// <summary>Reports whether the group of an entry is private to the running account, which owns the entry, and no access list names others.</summary>
    /// <param name="owner">The number of the account that owns the entry.</param>
    /// <param name="group">The number of its group.</param>
    /// <param name="path">A path of the entry.</param>
    /// <param name="followsLink">Whether a link in the last component is followed, as a path of an open descriptor needs.</param>
    public static bool Has(uint owner, uint group, string path, bool followsLink) =>
        owner == UnixStat.EffectiveUser() && Own.Value == group && !HasAccessList(path, followsLink);

    /// <summary>Returns the number of the group that has the name of an account and only this account, or <see langword="null"/>.</summary>
    /// <param name="user">The number of the account.</param>
    /// <param name="accounts">The lines of <c>/etc/passwd</c>.</param>
    /// <param name="groups">The lines of <c>/etc/group</c>.</param>
    public static uint? Find(uint user, IEnumerable<string> accounts, IEnumerable<string> groups)
    {
        const uint root = 0;
        var rows = accounts.Select(static line => line.Split(':')).Where(static row => row.Length >= 4).ToArray();
        if (rows.Where(row => IsNumber(row[2], user)).ToArray() is not [var own] || !uint.TryParse(own[3], out var group) || group == root
            || rows.Any(row => row != own && IsNumber(row[3], group)))
        {
            return null;
        }

        return groups.Select(static line => line.Split(':')).Where(row => row.Length >= 4 && IsNumber(row[2], group)).ToArray() is [var entry]
            && entry[0] == own[0]
            && entry[3].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).All(member => member == own[0])
                ? group
                : null;
    }

    private static bool IsNumber(string text, uint number) => uint.TryParse(text, out var value) && value == number;

    private static string[] Lines(string path)
    {
        try
        {
            return File.ReadAllLines(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // WHY: With an access list, the bits of the group in the mode are its mask, so they can stand for the right of another account.
    private static bool HasAccessList(string path, bool followsLink)
    {
        const string name = "system.posix_acl_access";
        const int noData = 61;
        const int notSupported = 95;
        var size = followsLink ? GetAttribute(path, name, null, 0) : GetLinkAttribute(path, name, null, 0);
        return size >= 0 || Marshal.GetLastPInvokeError() is not (noData or notSupported);
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libc", EntryPoint = "getxattr", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial nint GetAttribute(string path, string name, byte* value, nuint size);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [LibraryImport("libc", EntryPoint = "lgetxattr", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial nint GetLinkAttribute(string path, string name, byte* value, nuint size);
}
