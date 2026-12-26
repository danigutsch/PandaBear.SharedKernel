namespace SharedKernel.Sandbox;

/// <summary>Turns the settings that close access into the entries that a settings file needs for them.</summary>
internal static class AccessPolicy
{
    /// <summary>Adds the entries to the desired ones.</summary>
    /// <param name="settings">The settings.</param>
    /// <param name="homeDirectories">The home folders; the first one stands for <c>~</c>.</param>
    /// <param name="desired">The entries of the other settings.</param>
    public static DesiredSettings Complete(SettingsConfiguration settings, IReadOnlyList<string> homeDirectories, DesiredSettings desired) => desired with
    {
        EnableSandbox = settings.EnableSandbox,
        AutoAllowSandboxedCommands = settings.AutoAllowSandboxedCommands,
        RemoveUndeclaredAccess = settings.RemoveUndeclaredAccess,
        DeniedTools = settings.DenyReadTool ? [.. desired.DenyRead.SelectMany(static path => DeniedReads(path))] : [],
        DenyWrite = [.. desired.DenyWrite.Concat(GitFolders(settings.ProtectRepositoriesBelow, homeDirectories)).Distinct(StringComparer.Ordinal)],
        GitConfiguration = settings.GitConfiguration ?? new Dictionary<string, string>(),
    };

    /// <summary>Returns the rules for a file and for a folder with its content, because the path does not tell which one it is.</summary>
    private static string[] DeniedReads(string path)
    {
        // WHY: In a permission rule one leading slash means the folder of the settings file, and two mean the root of the file system.
        var rule = (path.StartsWith('/', StringComparison.Ordinal) ? "/" + path : path).TrimEnd('/');
        return [$"Read({rule})", $"Read({rule}/**)"];
    }

    /// <summary>Returns the hooks and the configuration of the repositories up to two levels below a folder. Code planted there runs outside the sandbox.</summary>
    private static IEnumerable<string> GitFolders(string? folder, IReadOnlyList<string> homeDirectories)
    {
        if (folder is null)
        {
            return [];
        }

        var root = folder.StartsWith("~/", StringComparison.Ordinal) ? Path.Join(homeDirectories[0], folder[2..]) : folder;
        return Folders(root)
            .SelectMany(static group => Folders(group).Prepend(group))
            .Select(static project => new DirectoryInfo(Path.Join(project, ".git")))
            .Where(static git => git.Exists && git.LinkTarget is null)
            .SelectMany(static git => (string[])[Path.Join(git.FullName, "hooks"), Path.Join(git.FullName, "config")]);
    }

    private static IEnumerable<string> Folders(string parent) => !Directory.Exists(parent)
        ? []
        : new DirectoryInfo(parent).EnumerateDirectories()
            .Where(static folder => folder.Name[0] != '.' && folder.LinkTarget is null)
            .Select(static folder => folder.FullName)
            .Order(StringComparer.Ordinal);
}
