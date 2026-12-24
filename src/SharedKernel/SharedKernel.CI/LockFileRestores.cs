namespace SharedKernel.CI;

/// <summary>
/// Plans the <c>dotnet restore --force-evaluate</c> runs that regenerate every lock file of a repository: one for the
/// solution, and one for each publish profile, <c>Properties/PublishProfiles/&lt;name&gt;.pubxml</c> beside exactly one
/// project file.
/// </summary>
internal static class LockFileRestores
{
    private const string ProfileDirectory = "Properties/PublishProfiles";

    private static readonly System.Buffers.SearchValues<char> ProfileNameCharacters =
        System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._-");

    /// <summary>Plans the restores of a repository whose files, relative to <paramref name="root"/> with <c>/</c>, are <paramref name="files"/>.</summary>
    /// <param name="root">The repository root, which the error names.</param>
    /// <param name="solution">The solution to restore, relative to the root, or <see langword="null"/> for the only one at the root.</param>
    /// <param name="files">The files of the repository.</param>
    /// <returns>The arguments of each <c>dotnet</c> run, in order, and what each restores.</returns>
    /// <exception cref="InvalidOperationException">The root has no single solution, or a publish profile has no single project.</exception>
    public static List<(string[] Arguments, string Label)> Plan(string root, string? solution, string[] files)
    {
        solution ??= SingleSolution(root, files);
        RefuseOption(solution);
        List<(string[] Arguments, string Label)> restores = [(["restore", solution, "--force-evaluate"], solution)];
        foreach (var profile in files.Where(static file => file.EndsWith(".pubxml", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal))
        {
            var directory = profile[..Math.Max(profile.AsSpan().LastIndexOf('/'), 0)];
            if (directory != ProfileDirectory && !directory.EndsWith("/" + ProfileDirectory, StringComparison.Ordinal))
            {
                continue;
            }

            var projectDirectory = directory[..^ProfileDirectory.Length];
            var projects = files
                .Where(file => file.StartsWith(projectDirectory, StringComparison.Ordinal)
                    && !file.AsSpan(projectDirectory.Length).Contains('/')
                    && file.EndsWith("proj", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (projects is not [var project])
            {
                throw new InvalidOperationException(
                    $"{profile} belongs to no single project: {(projectDirectory.Length == 0 ? "the root" : projectDirectory)} holds {projects.Length} project files.");
            }

            RefuseOption(project);
            var name = Path.GetFileNameWithoutExtension(profile);
            if (name.Length == 0 || name.AsSpan().ContainsAnyExcept(ProfileNameCharacters))
            {
                throw new InvalidOperationException($"{profile}: a publish profile name may hold only letters, digits, '.', '_', and '-', so that dotnet reads it as one value.");
            }

            restores.Add((["restore", project, "-p:PublishProfile=" + name, "--force-evaluate"], $"{project} ({name})"));
        }

        return restores;
    }

    private static void RefuseOption(string path)
    {
        if (path[0] is '-' or '@')
        {
            throw new InvalidOperationException($"{path} must not start with - or @, which dotnet reads as an option or a response file.");
        }
    }

    private static string SingleSolution(string root, string[] files)
    {
        var solutions = files
            .Where(static file => !file.Contains('/', StringComparison.Ordinal)
                && (file.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".sln", StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        return solutions is [var solution]
            ? solution
            : throw new InvalidOperationException(
                $"{root} names {(solutions.Length == 0 ? "no solution" : solutions.Length + " solutions")}; name the one whose lock files are regenerated with --solution.");
    }
}
