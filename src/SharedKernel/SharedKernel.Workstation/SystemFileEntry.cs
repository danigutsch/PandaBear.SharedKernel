namespace SharedKernel.Workstation;

/// <summary>A file of the repository that root installs below <c>/etc</c>.</summary>
/// <param name="source">The path of the source below the root of the repository, with <c>/</c> separators.</param>
/// <param name="target">
/// The absolute path below <c>/etc</c>. Places that give root access by themselves, such as <c>/etc/sudoers.d</c>, and those of other steps are
/// not accepted. Another file than one of dconf must also be in <see cref="SystemFilesDeclaration.OtherTargets"/>.
/// </param>
/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
public sealed class SystemFileEntry(string source, string target)
{
    private static readonly string[] GuardedNames =
        ["systemd", "ssh", "ufw", "wsl.conf", "anacrontab", "polkit-1", "udev", "init.d", "rc.local", "modprobe.d"];

    /// <summary>The beginnings of names, which also cover directories beside a file and the backups of the account databases.</summary>
    private static readonly string[] GuardedPrefixes = ["sudo", "passwd", "shadow", "group", "gshadow", "pam.", "cron", "ld.so.", "profile", "environment"];

    /// <summary>Gets the path of the source below the root of the repository.</summary>
    public string Source { get; } = source ?? throw new ArgumentNullException(nameof(source));

    /// <summary>Gets the absolute path below <c>/etc</c>.</summary>
    public string Target { get; } = target ?? throw new ArgumentNullException(nameof(target));

    /// <summary>Gets whether the target is a keyfile, a lock, or a profile of dconf, which only holds settings of desktop programs.</summary>
    internal bool IsForDconf => Target.Split('/') switch
    {
        ["", "etc", "dconf", "profile", _] => true,
        ["", "etc", "dconf", "db", var database, var file] => IsDatabase(database) && file != "locks",
        ["", "etc", "dconf", "db", var database, "locks", _] => IsDatabase(database),
        _ => false,
    };

    /// <summary>Gets why the entry is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !DeclarationRules.IsRelativePath(Source) => "source must be a path below the root of the repository.",
        _ when !IsBelowEtc(Target) => "target must be an absolute path below /etc.",
        _ when IsGuarded(Target["/etc/".Length..]) => $"target must not be {Target}, which can give root access or belongs to another command.",
        _ => null,
    };

    /// <summary>Reports whether a path is absolute, normalised, and below <c>/etc</c>.</summary>
    internal static bool IsBelowEtc(string path) => path.StartsWith("/etc/", StringComparison.Ordinal) && DeclarationRules.IsRelativePath(path[1..]);

    private static bool IsDatabase(string directory) => directory.Length > ".d".Length && directory.EndsWith(".d", StringComparison.Ordinal);

    /// <summary>Reports whether a path below <c>/etc</c> can give root access by itself, or another step of this library checks its content.</summary>
    internal static bool IsGuarded(string path) =>
        path == "default/ufw"
        || GuardedNames.Contains(path.Split('/')[0], StringComparer.Ordinal)
        || GuardedPrefixes.Any(prefix => path.StartsWith(prefix, StringComparison.Ordinal));
}
