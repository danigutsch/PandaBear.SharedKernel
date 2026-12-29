namespace SharedKernel.Workstation;

/// <summary>The login shell, the groups, and the umask of the account that runs the step.</summary>
/// <param name="loginShell">The absolute path of the login shell, which <c>/etc/shells</c> must list, or <see langword="null"/> to keep the present one.</param>
/// <param name="groups">The groups that the account is a member of. Its other groups stay.</param>
/// <param name="acknowledgedGroups">
/// The names of <paramref name="groups"/> whose rights you accept. Each must be named here, too, except for <c>render</c> and <c>kvm</c>,
/// because a group can give root access, such as <c>docker</c>.
/// </param>
/// <param name="umask">
/// The umask of every login of the account as three octal digits, such as <c>022</c>, or <see langword="null"/> to keep the present one. It must
/// leave the rights of the owner and take the right to write from the group and from others.
/// </param>
public sealed class AccountDeclaration(
    string? loginShell = null, IReadOnlyList<string>? groups = null, IReadOnlyList<string>? acknowledgedGroups = null, string? umask = null)
{
    /// <summary>Gets the absolute path of the login shell, or <see langword="null"/>.</summary>
    public string? LoginShell { get; } = loginShell;

    /// <summary>Gets the groups that the account is a member of.</summary>
    public IReadOnlyList<string> Groups { get; } = groups ?? [];

    /// <summary>Gets the groups whose rights are accepted.</summary>
    public IReadOnlyList<string> AcknowledgedGroups { get; } = acknowledgedGroups ?? [];

    /// <summary>Gets the umask of every login as three octal digits, or <see langword="null"/>.</summary>
    public string? Umask { get; } = umask;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem
    {
        get
        {
            if (LoginShell is null && Umask is null && Groups.Count == 0)
            {
                return "groups must have at least one name when loginShell and umask are missing.";
            }

            if (Umask is not (null or ['0', '2' or '3' or '6' or '7', '2' or '3' or '6' or '7']))
            {
                return "umask must be three octal digits that leave the rights of the owner and take the right to write from all others, such as 022.";
            }

            if (LoginShell is not null && !IsShell(LoginShell))
            {
                return "loginShell must be the absolute path of a shell, and not of nologin or false, which end every login.";
            }

            return DeclarationRules.Entries(Groups, "groups", "the name of a group", IsGroupName)
                ?? AcknowledgementProblem()
                ?? DeclarationRules.Entries(
                    AcknowledgedGroups, "acknowledgedGroups", "a group that groups names", name => Groups.Contains(name, StringComparer.Ordinal));
        }
    }

    /// <summary>Reports whether a value is a path that <c>/etc/passwd</c> can hold and whose program lets the account log in.</summary>
    private static bool IsShell(string path) =>
        path is ['/', ..]
        && DeclarationRules.IsRelativePath(path[1..])
        && !path.Contains(':', StringComparison.Ordinal)
        && path.Split('/')[^1] is not ("nologin" or "false");

    // WHY: usermod also takes the number of a group, and a list with commas. Both would hide which groups they name.
    private static bool IsGroupName(string name) => DeclarationRules.IsName(name, "_.-") && (char.IsAsciiLetter(name[0]) || name[0] == '_');

    private string? AcknowledgementProblem()
    {
        var group = Groups.FirstOrDefault(name => !PrivilegedGroups.IsHarmless(name) && !AcknowledgedGroups.Contains(name, StringComparer.Ordinal));
        return group is null
            ? null
            : $"groups names {group}, which {PrivilegedGroups.Reason(group) ?? "can have rights that this command does not know"}. Name it in acknowledgedGroups, too.";
    }
}
