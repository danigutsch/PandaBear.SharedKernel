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

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The files and links.</param>
    /// <param name="assets">The absolute directory that the sources are below.</param>
    /// <param name="home">The absolute home directory that the targets are below. On Linux no part of its path may be a symbolic link.</param>
    /// <param name="kinds">Further kinds by their names, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="declaration"/> is invalid, a directory is not absolute, or a kind has a name that is taken or not usable.
    /// </exception>
    public HomeFilesStep(HomeFilesDeclaration declaration, string assets, string home, IReadOnlyDictionary<string, IHomeFileKind>? kinds = null)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(assets);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        DeclarationRules.ThrowIfInvalid(Path.IsPathFullyQualified(assets) ? null : "The assets directory must be an absolute path.", nameof(assets));
        _declaration = declaration;
        _assets = assets;
        _home = HomeDescent.Normalize(home);
        Dictionary<string, string> variables = new(declaration.Variables, StringComparer.Ordinal) { [TemplateText.Home] = _home };
        _rules = HomeFileKinds.Rules(variables, kinds ?? new Dictionary<string, IHomeFileKind>());
    }

    /// <inheritdoc />
    public string Name => "home-files";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        List<PlannedChange?> changes = [];
        for (var index = 0; index < _declaration.Files.Count; index++)
        {
            var file = _declaration.Files[index];
            var rule = _rules.TryGetValue(file.Kind, out var known)
                ? known
                : throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture, $"files[{index}].kind {file.Kind} is not known. The kinds are {string.Join(", ", _rules.Keys)}."));
            changes.Add(await About(file.Target, async () => await Plan(file, rule, cancellationToken).ConfigureAwait(false)).ConfigureAwait(false));
        }

        foreach (var (target, text) in Links())
        {
            changes.Add(await About(target, () => Task.FromResult(new HomeLinkWrite(Descent(target), text).Plan())).ConfigureAwait(false));
        }

        return StepGuard.Planned([.. changes.OfType<PlannedChange>()]);
    }).ConfigureAwait(false);

    private static async Task<PlannedChange?> About(string target, Func<Task<PlannedChange?>> plan)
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

    private IEnumerable<(string Target, string Text)> Links() =>
    [
        .. _declaration.Files.Where(static file => file.AliasTarget is not null).Select(static file => (file.AliasTarget!, Path.GetFileName(file.Target))),
        .. _declaration.Links.Select(link => ($"{_declaration.LinkDirectory}/{link.Name}", link.Target)),
    ];

    private HomeDescent Descent(string target) => new(_home, RepositoryPath.Parse(target), AllowsGroupWrite: true);

    private async Task<PlannedChange?> Plan(HomeFile file, HomeFileRule rule, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows() && file.Kind == HomeFileKinds.Private)
        {
            throw new InvalidOperationException("The kind private needs the file permissions of Linux or macOS.");
        }

        var source = await Source(file, cancellationToken).ConfigureAwait(false);
        var descent = Descent(file.Target);
        var installed = await HomeWrite.Observe(descent, cancellationToken).ConfigureAwait(false);
        if (rule.KeepsExisting && installed is not null)
        {
            return null;
        }

        var content = await rule.Kind.Render(new HomeFileContext(_home, file, source, installed?.Content), cancellationToken).ConfigureAwait(false);
        return new HomeWrite(descent, installed, content, rule.Access, file.Executable).Plan();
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
