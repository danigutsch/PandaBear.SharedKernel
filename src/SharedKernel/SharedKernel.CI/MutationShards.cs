using System.Buffers;
using System.Globalization;
using System.IO.Enumeration;
using System.Text.Json;
using System.Xml.Linq;
using SharedKernel.IO;

namespace SharedKernel.CI;

/// <summary>Splits the source files of the project that a Stryker config mutates into shards of about equal size.</summary>
internal static class MutationShards
{
    private static readonly SearchValues<char> GlobCharacters = SearchValues.Create("*?[]!");

    /// <summary>
    /// Returns the source files of each shard of <paramref name="configFile"/>, relative to the mutated project, or one empty
    /// shard when the project fits in <paramref name="shardSourceLines"/> lines, no size is configured, or the config's
    /// <c>mutate</c> holds more than <c>**/*.cs</c> and exclusions of file names such as <c>!**/AssemblyInfo.cs</c>.
    /// </summary>
    /// <param name="root">The repository root.</param>
    /// <param name="configFile">The repository-relative Stryker config file.</param>
    /// <param name="shardSourceLines">The number of source lines of one shard, or <see langword="null"/> to never split.</param>
    /// <exception cref="InvalidOperationException">
    /// The config names a project that its test project does not reference, or a source path holds a glob character.
    /// </exception>
    public static IReadOnlyList<IReadOnlyList<string>> Of(string root, string configFile, int? shardSourceLines)
    {
        if (shardSourceLines is not { } size)
        {
            return [[]];
        }

        using var config = JsonDocument.Parse(BoundedReader.ReadAllText(RepositoryPath.Parse(configFile).ResolveUnder(root), BoundedReader.TextFileLimit));
        var stryker = config.RootElement.TryGetProperty("stryker-config", out var settings) && settings.ValueKind == JsonValueKind.Object ? settings : default;
        if (stryker.ValueKind != JsonValueKind.Object || !stryker.TryGetProperty("project", out var project) || project.ValueKind != JsonValueKind.String)
        {
            // WHY: Without a project there are no source files to count, so the config is one job.
            return [[]];
        }

        if (ExcludedNames(stryker) is not { } excluded)
        {
            return [[]];
        }

        var sources = Sources(ProjectDirectory(root, configFile, project.GetString()!))
            .Where(source => !excluded.Exists(name => FileSystemName.MatchesSimpleExpression(name, Path.GetFileName(source.Path), ignoreCase: false)))
            .ToArray();
        var shards = Pack(sources, size);
        return shards.Count == 1 ? [[]] : shards;
    }

    /// <summary>
    /// Packs <paramref name="sources"/> into as many shards as their lines need at <paramref name="size"/> lines each: the
    /// largest file first, each into the shard that is smallest so far. The result depends only on the paths and line counts.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> Pack(IReadOnlyList<(string Path, int Lines)> sources, int size)
    {
        var total = sources.Sum(static source => (long)source.Lines);
        var count = (int)Math.Clamp((total + size - 1) / size, 1, Math.Max(1, sources.Count));
        var shards = Enumerable.Range(0, count).Select(static _ => new List<string>()).ToArray();
        var lines = new long[count];
        foreach (var (path, sourceLines) in sources.OrderByDescending(static source => source.Lines).ThenBy(static source => source.Path, StringComparer.Ordinal))
        {
            var smallest = Array.IndexOf(lines, lines.Min());
            shards[smallest].Add(path);
            lines[smallest] += sourceLines;
        }

        return [.. shards.Select(static shard => (IReadOnlyList<string>)[.. shard.Order(StringComparer.Ordinal)])];
    }

    /// <summary>Returns the shard that <paramref name="shard"/> names as <c>index/count</c>, counted from one.</summary>
    /// <exception cref="InvalidOperationException">The value is not <c>index/count</c>, or the config does not have that many shards.</exception>
    public static IReadOnlyList<string> Select(IReadOnlyList<IReadOnlyList<string>> shards, string shard, string configFile)
    {
        var (index, count) = Parse(shard);
        return count == shards.Count && shards[0].Count > 0
            ? shards[index - 1]
            : throw CiConfigurationFile.Invalid(
                "--shard names " + shard + ", but " + configFile + " has " + (shards[0].Count == 0 ? "no shards" : shards.Count.ToString(CultureInfo.InvariantCulture) + " shards")
                + ". plan-mutation-tests lists them.");
    }

    /// <summary>Reads <paramref name="shard"/> as <c>index/count</c>, counted from one.</summary>
    /// <exception cref="InvalidOperationException">The value is not <c>index/count</c> with the index from one to the count.</exception>
    public static (int Index, int Count) Parse(string shard)
    {
        var parts = shard.Split('/');
        return parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var index)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            && index >= 1
            && index <= count
            ? (index, count)
            : throw CiConfigurationFile.Invalid("--shard must be <index>/<count>, such as 2/9, with the index from 1 to the count.");
    }

    // WHY: A shard passes its files as --mutate, which replaces the patterns of the config, so the shards must leave out what
    // the config leaves out.
    // ponytail: only "**/*.cs" and exclusions of the form "!**/<file name>" are read. A config with other patterns is one job
    // (null); splitting it needs a glob matcher.
    private static List<string>? ExcludedNames(JsonElement stryker)
    {
        var excluded = new List<string>();
        if (!stryker.TryGetProperty("mutate", out var mutate))
        {
            return excluded;
        }

        foreach (var pattern in mutate.ValueKind == JsonValueKind.Array ? mutate.EnumerateArray().Select(static entry => entry.GetString() ?? string.Empty) : [string.Empty])
        {
            if (pattern.StartsWith("!**/", StringComparison.Ordinal) && !pattern.AsSpan(4).ContainsAny("/[]{}"))
            {
                excluded.Add(pattern[4..]);
            }
            else if (pattern != "**/*.cs")
            {
                return null;
            }
        }

        return excluded;
    }

    private static string ProjectDirectory(string root, string configFile, string project)
    {
        var directory = Path.GetDirectoryName(RepositoryPath.Parse(configFile).ResolveUnder(root))!;
        var references = Directory.EnumerateFiles(directory, "*.csproj")
            .SelectMany(static testProject => XDocument.Load(testProject).Descendants("ProjectReference").Select(static reference => reference.Attribute("Include")?.Value))
            .OfType<string>()
            .Select(static reference => reference.Replace('\\', '/'))
            .Where(reference => string.Equals(Path.GetFileName(reference), project, StringComparison.Ordinal))
            .ToArray();
        return references.Length == 1
            ? Path.GetDirectoryName(Path.GetFullPath(Path.Combine(directory, references[0])))!
            : throw CiConfigurationFile.Invalid(
                configFile + ": \"project\" must name one project that the test project beside it references, so that mutation.shardSourceLines can count its source lines.");
    }

    private static (string Path, int Lines)[] Sources(string projectDirectory)
    {
        var sources = Directory.EnumerateFiles(projectDirectory, "*.cs", SearchOption.AllDirectories)
            .Select(file => (Path: Path.GetRelativePath(projectDirectory, file).Replace('\\', '/'), File: file))
            .Where(static source => !source.Path.StartsWith("bin/", StringComparison.Ordinal) && !source.Path.StartsWith("obj/", StringComparison.Ordinal))
            .Select(static source => (source.Path, Lines: File.ReadLines(source.File).Count()))
            .ToArray();

        // WHY: Each path reaches dotnet-stryker as the value of --mutate, which reads these characters as a glob or an exclusion.
        return Array.Find(sources, static source => source.Path.AsSpan().ContainsAny(GlobCharacters) || source.Path[0] == '-') is { Path: { } path }
            ? throw CiConfigurationFile.Invalid(path + " cannot be put in a shard: its path holds a glob character.")
            : sources;
    }
}
