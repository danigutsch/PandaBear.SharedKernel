using System.Globalization;
using SharedKernel.Convergence;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Makes files and symbolic links of the home directory match the ones that a repository keeps. It reads every source and every target before
/// the first change, never leaves the home directory, follows no symbolic link below it, and never removes a file.
/// </summary>
public sealed class HomeFilesStep : IConvergenceStep
{
    private readonly HomeFilesDeclaration _declaration;
    private readonly string _assets;
    private readonly string _home;
    private readonly Dictionary<string, HomeFileRule> _rules;
    private readonly List<string> _notes = [];
    private readonly List<string> _removals = [];
    private readonly string? _runtimeDirectory;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The files and links.</param>
    /// <param name="assets">The absolute directory that the sources are below.</param>
    /// <param name="home">The absolute home directory that the targets are below. On Linux no part of its path may be a symbolic link.</param>
    /// <param name="kinds">Further kinds by their names, or <see langword="null"/>.</param>
    /// <param name="runtimeDirectory">
    /// The runtime directory of the account, such as the value of <c>XDG_RUNTIME_DIR</c>, or <see langword="null"/> when it has none. It is the value of the
    /// variable <c>runtimeDirectory</c>. On Linux and macOS it must be a directory of the account with the permissions 0700, or the step is blocked.
    /// On Windows it is not used.
    /// </param>
    /// <param name="privateFiles">
    /// The declared private files, or <see langword="null"/>. With them, the settings of an agent get a host only from one of these files as it was delivered.
    /// </param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="declaration"/> or <paramref name="privateFiles"/> is invalid, a directory is not absolute, or a kind has a name that is taken or not usable.
    /// </exception>
    public HomeFilesStep(
        HomeFilesDeclaration declaration, string assets, string home, IReadOnlyDictionary<string, IHomeFileKind>? kinds = null,
        string? runtimeDirectory = null, PrivateFilesDeclaration? privateFiles = null)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(assets);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        DeclarationRules.ThrowIfInvalid(Path.IsPathFullyQualified(assets) ? null : "The assets directory must be an absolute path.", nameof(assets));
        DeclarationRules.ThrowIfInvalid(privateFiles?.Problem, nameof(privateFiles));
        _declaration = declaration;
        _assets = assets;
        _home = HomeDescent.Normalize(home);
        Dictionary<string, string> variables = new(declaration.Variables, StringComparer.Ordinal) { [TemplateText.Home] = _home };
        _runtimeDirectory = OperatingSystem.IsWindows() || string.IsNullOrEmpty(runtimeDirectory) ? null : runtimeDirectory;
        if (_runtimeDirectory is not null)
        {
            variables[TemplateText.RuntimeDirectory] = _runtimeDirectory;
        }

        _rules = HomeFileKinds.Rules(declaration, new SettingsHost(variables, privateFiles, note => Note(_notes, note), note => Note(_removals, note)), kinds ?? new Dictionary<string, IHomeFileKind>());
    }

    /// <inheritdoc />
    public string Name => "home-files";

    /// <summary>
    /// Gets what the last observation found that the user should know and that needs no change of the step, such as a credential helper that
    /// Git never asks, and what any observation found that a change removes on purpose, such as a host that was withdrawn.
    /// </summary>
    public IReadOnlyList<string> Notes => [.. _removals, .. _notes];

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        _notes.Clear();
        if (_runtimeDirectory is not null && !OperatingSystem.IsWindows())
        {
            _ = StagingDirectory.RequireExact(_runtimeDirectory);
        }

        List<PlannedChange?> changes = [];
        for (var index = 0; index < _declaration.Files.Count; index++)
        {
            var file = _declaration.Files[index];
            var rule = _rules.TryGetValue(file.Kind, out var known)
                ? known
                : throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture, $"files[{index}].kind {file.Kind} is not known. The kinds are {string.Join(", ", _rules.Keys)}."));
            changes.AddRange(await About(file.Target, async () => await Plan(file, rule, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false));
        }

        foreach (var (target, text) in _declaration.InstalledLinks)
        {
            changes.AddRange(await About(target, () => Task.FromResult<IReadOnlyList<PlannedChange?>>([Link(target, text)])).ConfigureAwait(false));
        }

        return StepGuard.Planned([.. changes.OfType<PlannedChange>()]);
    }).ConfigureAwait(false);

    private static void Note(List<string> notes, string note)
    {
        if (!notes.Contains(note, StringComparer.Ordinal))
        {
            notes.Add(note);
        }
    }

    private static async Task<IReadOnlyList<PlannedChange?>> About(string target, Func<Task<IReadOnlyList<PlannedChange?>>> plan)
    {
        try
        {
            return await plan().ConfigureAwait(false);
        }
        catch (Exception exception) when (StepGuard.IsHostFailure(exception))
        {
            throw new InvalidOperationException($"{target}: {exception.Message}", exception);
        }
    }

    private PlannedChange? Link(string target, string text)
    {
        var change = new HomeLinkWrite(Descent(target) with { IsLink = true }, text).Plan();
        return _declaration.LinkProblem(target, text, _home) is { } problem ? throw new InvalidOperationException(problem) : change;
    }

    private HomeDescent Descent(string target) => new(_home, RepositoryPath.Parse(target), AllowsGroupWrite: true);

    private async Task<IReadOnlyList<PlannedChange?>> Plan(HomeFile file, HomeFileRule rule, CancellationToken cancellationToken)
    {
        var source = await Source(file, cancellationToken).ConfigureAwait(false);
        return await new HomeFilePlan(rule, _declaration.Git).Changes(file, Descent(file.Target), source, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ReadOnlyMemory<byte>> Source(HomeFile file, CancellationToken cancellationToken)
    {
        try
        {
            var path = RepositoryPath.Parse(file.Source).ResolveUnder(_assets);
            return await InstalledFile.ReadContent(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (StepGuard.IsHostFailure(exception))
        {
            throw new InvalidOperationException($"The source {file.Source} cannot be read: {exception.Message}", exception);
        }
    }
}
