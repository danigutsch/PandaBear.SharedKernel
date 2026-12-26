namespace SharedKernel.Workstation;

/// <summary>The login shell and the groups of the account that runs the step.</summary>
/// <param name="loginShell">The absolute path of the login shell, which <c>/etc/shells</c> must list, or <see langword="null"/> to keep the present one.</param>
/// <param name="groups">The groups that the account is a member of. Its other groups stay.</param>
/// <param name="allowPrivilegedGroups">
/// The names of <paramref name="groups"/> that give root access or come close to it, such as <c>docker</c>. Each must be named here, too.
/// </param>
public sealed class AccountDeclaration(string? loginShell = null, IReadOnlyList<string>? groups = null, IReadOnlyList<string>? allowPrivilegedGroups = null)
{
    /// <summary>Gets the absolute path of the login shell, or <see langword="null"/>.</summary>
    public string? LoginShell { get; } = loginShell;

    /// <summary>Gets the groups that the account is a member of.</summary>
    public IReadOnlyList<string> Groups { get; } = groups ?? [];

    /// <summary>Gets the groups that give root access or come close to it and are permitted.</summary>
    public IReadOnlyList<string> AllowPrivilegedGroups { get; } = allowPrivilegedGroups ?? [];

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem
    {
        get
        {
            if (LoginShell is null && Groups.Count == 0)
            {
                return "groups must have at least one name when loginShell is missing.";
            }

            if (LoginShell is not null && !IsShell(LoginShell))
            {
                return "loginShell must be the absolute path of a shell, and not of nologin or false, which end every login.";
            }

            return DeclarationRules.Entries(Groups, "groups", "the name of a group", IsGroupName)
                ?? PermissionProblem()
                ?? DeclarationRules.Entries(
                    AllowPrivilegedGroups,
                    "allowPrivilegedGroups",
                    "a privileged group that groups names",
                    name => PrivilegedGroups.Reasons.ContainsKey(name) && Groups.Contains(name, StringComparer.Ordinal));
        }
    }

    /// <summary>Reports whether a value is a path that <c>/etc/passwd</c> can hold and whose program lets the account log in.</summary>
    private static bool IsShell(string path) =>
        path is ['/', ..]
        && DeclarationRules.IsRelativePath(path[1..])
        && !path.Contains(':', StringComparison.Ordinal)
        && path.Split('/')[^1] is not ("nologin" or "false");

    // WHY: usermod also takes the number of a group, and a list with commas. Both would pass by the list of privileged names.
    private static bool IsGroupName(string name) => DeclarationRules.IsName(name, "_.-") && (char.IsAsciiLetter(name[0]) || name[0] == '_');

    private string? PermissionProblem()
    {
        var unpermitted = Groups.FirstOrDefault(name => PrivilegedGroups.Reasons.ContainsKey(name) && !AllowPrivilegedGroups.Contains(name, StringComparer.Ordinal));
        return unpermitted is null ? null : $"groups names {unpermitted}, which {PrivilegedGroups.Reasons[unpermitted]}. Name it in allowPrivilegedGroups, too.";
    }
}
