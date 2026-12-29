namespace SharedKernel.Workstation;

/// <summary>The owner and the access control list of a Windows object, and what a private or trusted file requires of them. Every check fails closed. SharedKernel.Packages and SharedKernel.Secrets compile this file too.</summary>
/// <param name="Owner">The security identifier of the owner, or <see langword="null"/>.</param>
/// <param name="IsProtected">Whether the list takes no entries from its parent.</param>
/// <param name="IsLink">Whether the object is a reparse point, such as a junction.</param>
/// <param name="Rules">The entries.</param>
internal sealed record EngineAccessList(string? Owner, bool IsProtected, bool IsLink, IReadOnlyList<EngineAccessRule> Rules)
{
    private const string Administrators = "S-1-5-32-544";
    private const string LocalSystem = "S-1-5-18";

    /// <summary>The service <c>TrustedInstaller</c>, which owns <c>Program Files</c>. See https://learn.microsoft.com/windows/win32/secauthz/well-known-sids.</summary>
    private const string TrustedInstaller = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";

    private const uint ReadData = 0x00000001;

    /// <summary>To write, delete, or replace the object or its content, to change its rules or owner, and the generic rights that include these.</summary>
    private const uint Change = 0x00000002 | 0x00000004 | 0x00000010 | 0x00000040 | 0x00000100 | 0x00010000 | 0x00040000 | 0x00080000 | 0x10000000 | 0x40000000;

    /// <summary>Reports whether the object belongs to an account and only that account has access. A directory must also not inherit entries.</summary>
    /// <param name="account">The security identifier of the account.</param>
    /// <param name="isDirectory">Whether the object is a directory.</param>
    public bool IsPrivateTo(string account, bool isDirectory) =>
        !IsLink
        && Owner == account
        && (IsProtected || !isDirectory)
        && Rules.All(rule => rule.IsAllowed && rule.Account == account)
        && Rules.Any(static rule => !rule.IsForContentOnly && (rule.Rights & (ReadData | 0x10000000 | 0x80000000)) != 0);

    /// <summary>Reports whether only the account, the administrators, and the system can change a directory on the way to a file, or a trusted file.</summary>
    /// <param name="account">The security identifier of the account.</param>
    public bool IsTrustedAncestor(string account) => IsChangedOnlyBy(identifier => IsTrusted(identifier, account));

    /// <summary>Reports whether only the account, the administrators, the system, and the installer of Windows can change a program or its directory.</summary>
    /// <param name="account">The security identifier of the account.</param>
    public bool IsTrustedProgram(string account) => IsChangedOnlyBy(identifier => identifier == TrustedInstaller || IsTrusted(identifier, account));

    /// <summary>Reports whether no account besides the account, the administrators, and the system has any access to a file.</summary>
    /// <param name="account">The security identifier of the account.</param>
    public bool IsClosedToOthers(string account) =>
        !IsLink
        && IsTrusted(Owner, account)
        && Rules.All(rule => !rule.IsAllowed || rule.IsForContentOnly || IsTrusted(rule.Account, account));

    private bool IsChangedOnlyBy(Func<string?, bool> isTrusted) =>
        !IsLink
        && isTrusted(Owner)
        && Rules.All(rule => !rule.IsAllowed || rule.IsForContentOnly || (rule.Rights & Change) == 0 || isTrusted(rule.Account));

    private static bool IsTrusted(string? identifier, string account) => identifier is Administrators or LocalSystem || identifier == account;
}
