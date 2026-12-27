namespace SharedKernel.Workstation;

/// <summary>The kinds of files of the home directory: the ones of this library, and the ones that a host adds.</summary>
internal static class HomeFileKinds
{
    /// <summary>The kind whose target is a copy of the source.</summary>
    public const string Managed = "managed";

    /// <summary>The kind whose target is a copy that only the owner can read.</summary>
    public const string Private = "private";

    /// <summary>The kind that adds managed includes to the global Git configuration.</summary>
    public const string GitHome = "git-home";

    /// <summary>The kind that installs the file with the managed credential helper of Git.</summary>
    public const string GitCredential = "git-credential";

    /// <summary>The kind whose target is a script that the profile of PowerShell runs.</summary>
    public const string PowerShell = "powershell-profile";

    private const string GitTemplate = "git-template";
    private const string GitInclude = "git-include";

    /// <summary>Reports whether a kind needs what <see cref="GitDeclaration"/> declares.</summary>
    public static bool IsGit(string kind) => kind is GitHome or GitCredential or GitTemplate or GitInclude;

    /// <summary>Returns the rule of every kind by its name.</summary>
    /// <param name="declaration">The files, and what their kinds share.</param>
    /// <param name="variables">The variables of the templates.</param>
    /// <param name="note">Receives what the user should know and what stops nothing.</param>
    /// <param name="added">The kinds of the host.</param>
    /// <exception cref="ArgumentException">A kind of the host has no usable name, is <see langword="null"/>, or has the name of another kind.</exception>
    public static Dictionary<string, HomeFileRule> Rules(
        HomeFilesDeclaration declaration, IReadOnlyDictionary<string, string> variables, Action<string> note, IReadOnlyDictionary<string, IHomeFileKind> added)
    {
        ComputedFileKind copy = new(static context => context.Source);
        Dictionary<string, HomeFileRule> rules = new(StringComparer.Ordinal)
        {
            [Managed] = new(copy, HomeFileAccess.Readable),
            [Private] = new(copy, HomeFileAccess.OwnerOnly),
            ["create"] = new(copy, HomeFileAccess.OwnerOnly, KeepsExisting: true),
            ["template"] = new(new ComputedFileKind(context => TemplateText.Render(context.Source.Span, variables)), HomeFileAccess.Readable),
            ["merge-json"] = new(new ComputedFileKind(static context => JsonMembers.Merge(context.Installed, context.Source)), HomeFileAccess.OwnerOnly),
            ["terminal-settings"] = new(new ComputedFileKind(static context => TerminalSettings.Merge(context.Installed, context.Source)), HomeFileAccess.OwnerOnly),
            ["json-settings"] = new(new JsonSettingsKind(variables), HomeFileAccess.OwnerOnly),
            ["codex-settings"] = new(new CodexSettingsKind(variables), HomeFileAccess.OwnerOnly),
            ["line"] = new(new ComputedFileKind(static context => LineText.Ensure(context.Installed, context.Source)), HomeFileAccess.Kept),
            [PowerShell] = new(copy, HomeFileAccess.Readable)
            {
                Planner = async (script, source, cancellationToken) =>
                    await new PowerShellProfile(new PowerShellProgram(script.Home), note).Plan(script, source, cancellationToken).ConfigureAwait(false),
            },
        };
        if (declaration.Git is { } git)
        {
            AddGit(rules, git, declaration.Files, variables, note);
        }

        foreach (var (name, kind) in added)
        {
            if (kind is null || !DeclarationRules.IsName(name, "-") || !rules.TryAdd(name, new HomeFileRule(kind, HomeFileAccess.OwnerOnly)))
            {
                throw new ArgumentException($"The kind {name} must have a name of its own, made of letters, digits, and -.", nameof(added));
            }
        }

        return rules;
    }

    private static void AddGit(
        Dictionary<string, HomeFileRule> rules, GitDeclaration git, IReadOnlyList<HomeFile> files, IReadOnlyDictionary<string, string> variables, Action<string> note)
    {
        GitProgram program = new(variables[TemplateText.Home]);
        rules[GitHome] = new(new GitHomeKind(program, git, note), HomeFileAccess.OwnerOnly, UsesGitLock: true);
        rules[GitTemplate] = new(new GitTemplateKind(program, git, variables), HomeFileAccess.OwnerOnly, UsesGitLock: true);
        rules[GitInclude] = new(new GitIncludeKind(program), HomeFileAccess.OwnerOnly, UsesGitLock: true);
        if (git.Credentials.Count != 0)
        {
            var targets = files.Select(static file => file.Target).ToHashSet(StringComparer.Ordinal);
            rules[GitCredential] = new(new GitCredentialKind(program, git.Credentials, targets), HomeFileAccess.Readable);
        }
    }
}
