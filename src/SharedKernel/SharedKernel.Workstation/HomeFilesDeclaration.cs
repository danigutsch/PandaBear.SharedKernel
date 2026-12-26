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
/// <param name="powerShell">The markers of a file of the kind <c>powershell-profile</c>. They are required with such a file.</param>
/// <exception cref="ArgumentNullException"><paramref name="files"/> is <see langword="null"/>.</exception>
public sealed class HomeFilesDeclaration(
    IReadOnlyList<HomeFile> files,
    IReadOnlyDictionary<string, string>? variables = null,
    string? linkDirectory = null,
    IReadOnlyList<HomeLink>? links = null,
    GitDeclaration? git = null,
    PowerShellDeclaration? powerShell = null)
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

    /// <summary>Gets the markers of the managed block of a PowerShell profile, or <see langword="null"/>.</summary>
    public PowerShellDeclaration? PowerShell { get; } = powerShell;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem =>
        Entries(Files, "files", static file => file is null ? "target is missing." : file.Problem)
        ?? Variables.Select(static variable => VariableProblem(variable.Key, variable.Value)).FirstOrDefault(static problem => problem is not null)
        ?? LinkDirectoryProblem
        ?? Entries(Links, "links", static link => link is null ? "name is missing." : link.Problem)
        ?? TargetProblem()
        ?? (Git?.Problem is { } problem ? $"git.{problem}" : GitDeclaration.ProblemOf(Git, Files))
        ?? PowerShellProblem;

    private string? PowerShellProblem => PowerShell?.Problem is { } problem
        ? $"powerShell.{problem}"
        : Files.Where(static file => file.Kind == HomeFileKinds.PowerShell).ToArray() switch
        {
            [] => null,
            _ when PowerShell is null => $"files of the kind {HomeFileKinds.PowerShell} need the property powerShell.",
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
        _ => value is null ? $"variables has no value for {name}." : null,
    };

    private static string? Entries<T>(IReadOnlyList<T> entries, string property, Func<T, string?> problem) => entries
        .Select((entry, index) => problem(entry) is { } text ? string.Create(CultureInfo.InvariantCulture, $"{property}[{index}].{text}") : null)
        .FirstOrDefault(static text => text is not null);

    private string? TargetProblem() => PlaceProblem(
    [
        .. Files.Select(static file => file.Target),
        .. Files.Select(static file => file.AliasTarget).OfType<string>(),
        .. Links.Select(link => $"{LinkDirectory}/{link.Name}"),
    ]);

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
