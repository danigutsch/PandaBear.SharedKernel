namespace SharedKernel.Backups.Restic;

/// <summary>The owner and the access control list of a Windows object, and what the scheduled backup requires of them. Every check fails closed.</summary>
/// <param name="Owner">The security identifier of the owner.</param>
/// <param name="Protected">Whether the list takes no entries from its parent.</param>
/// <param name="Rules">The entries, or <see langword="null"/> when the object has no list and is open to everyone.</param>
/// <param name="IsLink">Whether the object is a reparse point such as a junction, whose owner decides where the path leads.</param>
internal sealed record AccessList(string? Owner, bool Protected, IReadOnlyList<AccessRule>? Rules, bool IsLink = false)
{
    /// <summary>The group of the administrators.</summary>
    public const string Administrators = "S-1-5-32-544";

    /// <summary>The account of the system.</summary>
    public const string LocalSystem = "S-1-5-18";

    /// <summary>The account of Windows that owns directories such as <c>Program Files</c>.</summary>
    public const string TrustedInstaller = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";

    private const uint Full = 0x001f01ff;
    private const uint Read = 0x00120089;
    private const uint Write = 0x00120116;
    private const uint Execute = 0x001200a0;

    /// <summary>To delete or rename entries of the directory or the directory itself, or to change its rules or its owner.</summary>
    private const uint Replace = 0x00000040 | 0x00010000 | 0x00040000 | 0x00080000;

    /// <summary>Gets whether the administrators or the system own the object.</summary>
    public bool IsOwnedByAdministrators => Owner is Administrators or LocalSystem;

    /// <summary>Reports whether a task has exactly full access for administrators and the system, and read and execute access for its account.</summary>
    /// <param name="account">The security identifier of the account that runs the task.</param>
    public bool IsTrustedTask(string account)
    {
        if (!IsOwnedByAdministrators || !Protected || Rules is null || !Rules.All(rule => rule.Allow && (rule.Sid is Administrators or LocalSystem || rule.Sid == account)))
        {
            return false;
        }

        return (Rights(Administrators) & Full) == Full && (Rights(LocalSystem) & Full) == Full && Rights(account) == (Read | Execute);
    }

    /// <summary>Gets whether only administrators and the system can change a file or directory.</summary>
    public bool IsWritableOnlyByAdministrators => !IsLink && IsOwnedByAdministrators && Protected && Rules is { Count: > 0 }
        && Rules.All(static rule => !rule.Allow || rule.Sid is Administrators or LocalSystem || (Map(rule.Mask) & ~(Read | Execute)) == 0);

    /// <summary>Gets whether only administrators and the system have any access to a file or directory.</summary>
    public bool IsPrivateToAdministrators => IsWritableOnlyByAdministrators
        && Rules!.All(static rule => !rule.Allow || rule.Sid is Administrators or LocalSystem);

    /// <summary>
    /// Gets whether only administrators, the system, and the installer of Windows can move or replace the directories in a directory. Whoever can
    /// replace the protected directory decides which program the task starts.
    /// </summary>
    public bool KeepsDirectories => !IsLink && Owner is Administrators or LocalSystem or TrustedInstaller && Rules is { Count: > 0 }
        && Rules.All(static rule => !rule.Allow || rule.IsForContentOnly || rule.Sid is Administrators or LocalSystem or TrustedInstaller || (Map(rule.Mask) & Replace) == 0);

    /// <summary>Reports whether a file belongs to an account and has no entry for anyone else.</summary>
    /// <param name="account">The security identifier of the account.</param>
    public bool IsPrivateTo(string account) => !IsLink && Owner == account && Protected && Rules is { Count: > 0 } && Rules.All(rule => rule.Allow && rule.Sid == account);

    private uint Rights(string sid) => Rules!.Where(rule => rule.Sid == sid).Aggregate(0u, static (rights, rule) => rights | Map(rule.Mask));

    /// <summary>Returns a mask with the generic rights replaced by those of files.</summary>
    private static uint Map(int mask)
    {
        var bits = unchecked((uint)mask);
        return (bits & 0x0fffffff)
            | ((bits & 0x10000000) != 0 ? Full : 0)
            | ((bits & 0x20000000) != 0 ? Execute : 0)
            | ((bits & 0x40000000) != 0 ? Write : 0)
            | ((bits & 0x80000000) != 0 ? Read : 0);
    }
}
