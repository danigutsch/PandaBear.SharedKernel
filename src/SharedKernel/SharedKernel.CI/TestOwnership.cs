namespace SharedKernel.CI;

/// <summary>Decides which test projects own a source project, for the coverage gate.</summary>
internal static class TestOwnership
{
    /// <summary>
    /// Returns the file name, without extension, of the nearest project file in the directory of <paramref name="sourcePath"/>
    /// or one above it that is still under <paramref name="root"/>, or <see langword="null"/> when there is none.
    /// </summary>
    public static string? SourceProject(string root, string sourcePath)
    {
        var top = Path.GetFullPath(root);
        var directory = Path.GetDirectoryName(Path.GetFullPath(sourcePath, top));
        while (directory is not null && directory.StartsWith(top, StringComparison.Ordinal))
        {
            if (Directory.Exists(directory))
            {
                var project = Directory.EnumerateFiles(directory, "*.csproj").Order(StringComparer.Ordinal).FirstOrDefault();
                if (project is not null)
                {
                    return Path.GetFileNameWithoutExtension(project);
                }
            }

            if (directory.Length == top.Length)
            {
                break;
            }

            directory = Path.GetDirectoryName(directory);
        }

        return null;
    }

    /// <summary>
    /// Returns whether <paramref name="testProject"/> owns <paramref name="sourcePath"/>, which belongs to
    /// <paramref name="sourceProject"/>: a non-owner never does, a test project owns the source project that its name gives, and an explicit
    /// owner entry adds the files it covers.
    /// </summary>
    public static bool Owns(CoverageOwnership ownership, string testProject, string sourcePath, string? sourceProject)
    {
        if (ProjectSelector.Match(ownership.NonOwners ?? [], testProject) is not null)
        {
            return false;
        }

        if (sourceProject is not null && string.Equals(NamedSourceProject(testProject), sourceProject, StringComparison.Ordinal))
        {
            return true;
        }

        return (ownership.Owners ?? []).Any(owner =>
            ProjectSelector.Match([owner.Tests], testProject) is not null && ProjectSelector.Match(owner.Covers, sourcePath) is not null);
    }

    /// <summary>
    /// Returns the source project that a test project name gives: <c>X.Tests</c> and <c>X.Tests.&lt;Type&gt;</c> give
    /// <c>X</c> (so <c>X.Analyzers.Tests</c> gives <c>X.Analyzers</c>), and <c>X.GeneratorTests</c> gives
    /// <c>X.SourceGenerator</c>. Any other name gives <see langword="null"/>.
    /// </summary>
    private static string? NamedSourceProject(string testProject)
    {
        const string Generator = ".GeneratorTests";
        const string Tests = ".Tests";
        if (testProject.EndsWith(Generator, StringComparison.Ordinal))
        {
            return testProject[..^Generator.Length] + ".SourceGenerator";
        }

        if (testProject.EndsWith(Tests, StringComparison.Ordinal))
        {
            return testProject[..^Tests.Length];
        }

        // X.Tests.<Type>: one more segment, the test type, follows the marker.
        var marker = testProject.LastIndexOf(Tests + ".", StringComparison.Ordinal);
        var type = marker < 0 ? string.Empty : testProject[(marker + Tests.Length + 1)..];
        return type.Length > 0 && !type.Contains('.', StringComparison.Ordinal) ? testProject[..marker] : null;
    }
}
