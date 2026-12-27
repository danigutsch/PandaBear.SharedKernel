using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>The files and links of a home directory that a repository keeps.</summary>
/// <param name="files">The files. No target is named twice or lies below another one.</param>
/// <param name="variables">
/// The variables of <c>template</c> files, which name one as <c>{{name}}</c>. The variable <c>home</c> is always the home directory.
/// </param>
/// <param name="linkDirectory">The directory of <paramref name="links"/> below the home directory. It is required with links.</param>
/// <param name="links">The symbolic links in <paramref name="linkDirectory"/>.</param>
/// <param name="git">What the files of the Git kinds share. It is required with such a file.</param>
/// <exception cref="ArgumentNullException"><paramref name="files"/> is <see langword="null"/>.</exception>
public sealed class HomeFilesDeclaration(
    IReadOnlyList<HomeFile> files,
    IReadOnlyDictionary<string, string>? variables = null,
    string? linkDirectory = null,
    IReadOnlyList<HomeLink>? links = null,
    GitDeclaration? git = null)
{
    /// <summary>Gets the files.</summary>
    public IReadOnlyList<HomeFile> Files { get; } = files ?? throw new ArgumentNullException(nameof(files));

    /// <summary>Gets the variables of the templates.</summary>
    public IReadOnlyDictionary<string, string> Variables { get; } = variables ?? new Dictionary<string, string>();

    /// <summary>Gets the directory of the links below the home directory, or <see langword="null"/>.</summary>
    public string? LinkDirectory { get; } = linkDirectory;

    /// <summary>Gets the symbolic links.</summary>
    public IReadOnlyList<HomeLink> Links { get; } = links ?? [];

    /// <summary>Gets what the files of the Git kinds share, or <see langword="null"/>.</summary>
    public GitDeclaration? Git { get; } = git;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem =>
        Entries(Files, "files", static file => file is null ? "target is missing." : file.Problem)
        ?? Variables.Select(static variable => VariableProblem(variable.Key, variable.Value)).FirstOrDefault(static problem => problem is not null)
        ?? LinkDirectoryProblem
        ?? Entries(Links, "links", static link => link is null ? "name is missing." : link.Problem)
        ?? PlaceProblem(Targets)
        ?? (Git?.Problem is { } problem ? $"git.{problem}" : GitDeclaration.ProblemOf(Git, Files))
        ?? PowerShellProblem;

    private string? PowerShellProblem => Files.Where(static file => file.Kind == HomeFileKinds.PowerShell).ToArray() switch
    {
        [] => null,
        [var file] => PowerShellProfile.TargetProblem(file.Target) is { } target ? $"files of the kind {HomeFileKinds.PowerShell} {target}" : null,
        _ => $"files must have at most one file of the kind {HomeFileKinds.PowerShell}.",
    };

    private string? LinkDirectoryProblem => LinkDirectory is null
        ? Links.Count == 0 ? null : "linkDirectory is missing."
        : DeclarationRules.IsRelativePath(LinkDirectory) ? null : "linkDirectory must be a path below the home directory.";

    private static string? VariableProblem(string name, string? value) => name switch
    {
        _ when !TemplateText.IsVariable(name) => "variables must have names that start with a letter and are made of letters, digits, and _.",
        TemplateText.Home => $"variables must not declare {TemplateText.Home}, which is always the home directory.",
        TemplateText.RuntimeDirectory => $"variables must not declare {TemplateText.RuntimeDirectory}, which is always the runtime directory of the account.",
        _ => value is null ? $"variables has no value for {name}." : null,
    };

    private static string? Entries<T>(IReadOnlyList<T> entries, string property, Func<T, string?> problem) => entries
        .Select((entry, index) => problem(entry) is { } text ? string.Create(CultureInfo.InvariantCulture, $"{property}[{index}].{text}") : null)
        .FirstOrDefault(static text => text is not null);

    /// <summary>Gets every entry below the home directory that the declaration writes.</summary>
    internal string[] Targets =>
    [
        .. Files.Select(static file => file.Target),
        .. InstalledLinks.Select(static link => link.Target),
    ];

    /// <summary>Gets every link and alias as a path below the home directory, with what it holds.</summary>
    internal IEnumerable<(string Target, string Text)> InstalledLinks =>
    [
        .. Files.Where(static file => file.AliasTarget is not null).Select(static file => (file.AliasTarget!, Path.GetFileName(file.Target))),
        .. Links.Select(link => ($"{LinkDirectory}/{link.Name}", link.Target)),
    ];

    /// <summary>Returns what a path leads to once the declared links exist, also when one is a directory on the way. Links that lead to each other end at one of them.</summary>
    /// <param name="path">The full path.</param>
    /// <param name="home">The home directory.</param>
    internal string BehindLinks(string path, string home)
    {
        // WHY: The step creates no link on Windows, and refuses the declaration when it comes to one.
        if (OperatingSystem.IsWindows())
        {
            return path;
        }

        var links = InstalledLinks.Select(link => (Path: Path.GetFullPath(Path.Join(home, link.Target)), link.Text)).ToArray();
        for (var followed = 0; followed < links.Length; followed++)
        {
            var (link, text) = Array.Find(links, link => path == link.Path || path.StartsWith(link.Path + Path.DirectorySeparatorChar, StringComparison.Ordinal));
            if (link is null)
            {
                break;
            }

            path = Path.GetFullPath(Path.Join(text, path[link.Length..]), Path.GetDirectoryName(link)!);
        }

        return path;
    }

    /// <summary>Returns why a link would lead to nothing, or <see langword="null"/>. A file or a directory that the declaration creates counts as present.</summary>
    /// <param name="target">The link below the home directory.</param>
    /// <param name="text">What the link holds.</param>
    /// <param name="home">The home directory.</param>
    internal string? LinkProblem(string target, string text, string home)
    {
        if (Links.Any(link => link.MayBeMissing && $"{LinkDirectory}/{link.Name}" == target))
        {
            return null;
        }

        var end = BehindLinks(Path.GetFullPath(Path.Join(home, target)), home);
        var isDeclared = Files.Select(file => Path.GetFullPath(Path.Join(home, file.Target)))
            .Any(file => file == end || file.StartsWith(end + Path.DirectorySeparatorChar, StringComparison.Ordinal));
        return isDeclared || Leads(end)
            ? null
            : $"The link leads to {text}, and nothing that homeFiles declares or that exists is there. Install it first, or declare the link with mayBeMissing.";
    }

    // WHY: A link that leads to nothing exists too, so only its end tells.
    private static bool Leads(string path) => Path.Exists(path) && Path.Exists(File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? path);

    /// <summary>Returns why the entries cannot all exist together, or belong to another step, or <see langword="null"/>.</summary>
    /// <param name="all">Every entry below the home directory that a step writes.</param>
    internal static string? PlaceProblem(string[] all)
    {
        HashSet<string> targets = new(StringComparer.Ordinal);
        var foreign = all.FirstOrDefault(IsOfAnotherStep);
        if (foreign is not null)
        {
            return $"files names the target {foreign}, which belongs to the steps authorized-keys and ssh-client.";
        }

        var repeated = all.FirstOrDefault(target => !targets.Add(target));
        if (repeated is not null)
        {
            return $"files names the target {repeated} more than once, also counting aliases and links.";
        }

        return all
            .SelectMany(static target => Directories(target).Select(directory => (Target: target, Directory: directory)))
            .Where(pair => targets.Contains(pair.Directory))
            .Select(static pair => $"files names {pair.Directory} as a target and as the directory of {pair.Target}.")
            .FirstOrDefault();
    }

    /// <summary>Reports whether another step writes the target. The comparison ignores case, because the file system of a Mac does.</summary>
    private static bool IsOfAnotherStep(string target) =>
        target.Equals(".ssh", StringComparison.OrdinalIgnoreCase)
        || target.Equals(".ssh/config", StringComparison.OrdinalIgnoreCase)
        || target.StartsWith(".ssh/authorized_keys", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> Directories(string target) =>
        target.Select(static (character, index) => (character, index)).Where(static pair => pair.character == '/').Select(pair => target[..pair.index]);
}
