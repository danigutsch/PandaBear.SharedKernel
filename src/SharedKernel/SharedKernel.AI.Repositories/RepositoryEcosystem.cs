using System.Diagnostics.CodeAnalysis;

namespace SharedKernel.AI.Repositories;

/// <summary>
/// A package ecosystem that a repository builds with, such as .NET or npm. Only the catalog values exist, so a parsed
/// ecosystem is always valid.
/// </summary>
public sealed class RepositoryEcosystem
{
    /// <summary>.NET, found by a <c>*.csproj</c>, a <c>*.slnx</c> or a <c>global.json</c>.</summary>
    public static readonly RepositoryEcosystem Dotnet = new("dotnet", ["global.json"], [".csproj", ".slnx"]);

    /// <summary>npm, found by a <c>package.json</c>.</summary>
    public static readonly RepositoryEcosystem Npm = new("npm", ["package.json"], []);

    /// <summary>Python, found by a <c>pyproject.toml</c>.</summary>
    public static readonly RepositoryEcosystem Python = new("python", ["pyproject.toml"], []);

    /// <summary>Rust, found by a <c>Cargo.toml</c>.</summary>
    public static readonly RepositoryEcosystem Rust = new("rust", ["Cargo.toml"], []);

    /// <summary>Go, found by a <c>go.mod</c>.</summary>
    public static readonly RepositoryEcosystem Go = new("go", ["go.mod"], []);

    private static readonly HashSet<string> VendoredDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", "bower_components", "vendor", "vendors", "third_party", "third-party", "thirdparty", "3rdparty",
        "extern", "external", "externals", ".venv", "venv", "site-packages", "testdata",
    };

    private readonly string[] _fileNames;
    private readonly string[] _extensions;

    private RepositoryEcosystem(string id, string[] fileNames, string[] extensions)
    {
        Id = id;
        _fileNames = fileNames;
        _extensions = extensions;
    }

    /// <summary>Gets every ecosystem, in the order that <see cref="Detect"/> lists them.</summary>
    public static IReadOnlyList<RepositoryEcosystem> All { get; } = [Dotnet, Npm, Python, Rust, Go];

    /// <summary>Gets the ID that configuration files use.</summary>
    public string Id { get; }

    /// <summary>Looks up the ecosystem with the ID <paramref name="text"/>, compared exactly.</summary>
    /// <param name="text">The ID.</param>
    /// <param name="ecosystem">The ecosystem, or <see langword="null"/> when none has that ID.</param>
    /// <returns><see langword="false"/> when no ecosystem has that ID.</returns>
    public static bool TryParse(string? text, [NotNullWhen(true)] out RepositoryEcosystem? ecosystem)
    {
        ecosystem = All.FirstOrDefault(candidate => string.Equals(candidate.Id, text, StringComparison.Ordinal));
        return ecosystem is not null;
    }

    /// <summary>
    /// Finds the ecosystems of a repository from the names of its files. A marker file counts anywhere except below a
    /// directory that conventionally holds the code of others, such as <c>node_modules</c>, <c>vendor</c> or
    /// <c>third_party</c>, whose name is compared without case.
    /// </summary>
    /// <param name="paths">The paths of the files, relative to the repository root, with <c>/</c> separators. Use the files of the default branch.</param>
    /// <returns>The ecosystems, once each, in the order of <see cref="All"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paths"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<RepositoryEcosystem> Detect(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        HashSet<RepositoryEcosystem> found = [];
        foreach (var path in paths)
        {
            var segments = path.Split('/');
            if (segments.Take(segments.Length - 1).Any(VendoredDirectories.Contains))
            {
                continue;
            }

            found.UnionWith(All.Where(ecosystem => ecosystem.IsMarker(segments[^1])));
        }

        return [.. All.Where(found.Contains)];
    }

    /// <summary>Returns the ID.</summary>
    /// <returns>The ID.</returns>
    public override string ToString() => Id;

    private bool IsMarker(string fileName) =>
        _fileNames.Contains(fileName, StringComparer.Ordinal)
        || _extensions.Any(extension => fileName.Length > extension.Length && fileName.EndsWith(extension, StringComparison.Ordinal));
}
