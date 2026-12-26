using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace SharedKernel.CI;

/// <summary>Finds and reads Cobertura coverage reports, merging the lines of every report that names a source file.</summary>
internal static partial class CoberturaReport
{
    /// <summary>The file name pattern of the Cobertura reports that <c>run --coverage</c> writes and a report directory is searched for.</summary>
    public const string FilePattern = "*.cobertura*.xml";

    private static readonly XmlReaderSettings Settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

    /// <summary>
    /// Returns the report files that <paramref name="reports"/> name: each file itself, and the <see cref="FilePattern"/>
    /// files of each directory, searched recursively.
    /// </summary>
    /// <exception cref="InvalidDataException">A path does not exist, or the paths name no report.</exception>
    public static string[] Find(string root, IEnumerable<string> reports)
    {
        var files = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var report in reports)
        {
            var path = Path.GetFullPath(report, root);
            if (Directory.Exists(path))
            {
                files.UnionWith(Directory.EnumerateFiles(path, FilePattern, SearchOption.AllDirectories));
            }
            else if (File.Exists(path))
            {
                files.Add(path);
            }
            else
            {
                throw new InvalidDataException("The coverage report does not exist: " + report + ".");
            }
        }

        return files.Count == 0 ? throw new InvalidDataException("No Cobertura report was found in " + string.Join(", ", reports) + ".") : [.. files];
    }

    /// <summary>Reads the line coverage of each source file that <paramref name="isIncluded"/> accepts, by repository-relative path.</summary>
    /// <remarks>
    /// A document type declaration is refused, so a report cannot expand entities or reach another file. A line is hit
    /// when any report hits it, and its conditions are those of the report that covers the most. When hashes are supplied,
    /// each report must match its recorded bytes before parsing.
    /// </remarks>
    /// <exception cref="InvalidDataException">A report is not Cobertura or has an invalid line.</exception>
    /// <exception cref="XmlException">A report is not well-formed XML or declares a document type.</exception>
    public static Dictionary<string, Dictionary<int, LineCoverage>> Read(
        string root, IEnumerable<string> files, Func<string, bool> isIncluded, IReadOnlyDictionary<string, string>? hashes = null)
    {
        var result = new Dictionary<string, Dictionary<int, LineCoverage>>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            ReadInto(root, file, isIncluded, hashes, result);
        }

        return result;
    }

    /// <summary>
    /// Reads like <see cref="Read"/>, but keeps the lines of each test project apart: by the test project name that
    /// <see cref="TestProject"/> gives, and then by repository-relative path.
    /// </summary>
    /// <exception cref="InvalidDataException">A report is not Cobertura, has an invalid line, or is not in a <c>&lt;test project&gt;/&lt;target framework&gt;</c> directory.</exception>
    /// <exception cref="XmlException">A report is not well-formed XML or declares a document type.</exception>
    public static Dictionary<string, Dictionary<string, Dictionary<int, LineCoverage>>> ReadByTestProject(
        string root, IEnumerable<string> files, Func<string, bool> isIncluded)
    {
        var result = new Dictionary<string, Dictionary<string, Dictionary<int, LineCoverage>>>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var project = TestProject(root, file);
            if (!result.TryGetValue(project, out var lines))
            {
                lines = new Dictionary<string, Dictionary<int, LineCoverage>>(StringComparer.Ordinal);
                result.Add(project, lines);
            }

            ReadInto(root, file, isIncluded, hashes: null, lines);
        }

        return result;
    }

    /// <summary>Returns the test project of a report written in the per-module layout, <c>&lt;test project&gt;/&lt;target framework&gt;/&lt;report&gt;</c>.</summary>
    /// <exception cref="InvalidDataException">The report is not at least two directories below the root.</exception>
    public static string TestProject(string root, string reportFile)
    {
        var relative = Relative(reportFile, root);
        var segments = relative?.Split('/');
        return segments is { Length: >= 3 }
            ? segments[^3]
            : throw new InvalidDataException((relative ?? reportFile)
                + " is not in a <test project>/<target framework> directory, which test ownership needs to attribute a report to its test project.");
    }

    /// <summary>Requires a Cobertura report of each test project, and makes every report name the files of the repository by their path in it.</summary>
    /// <exception cref="InvalidOperationException">A test project has no report.</exception>
    public static void Prepare(string root, string results, IEnumerable<string> projects)
    {
        // WHY: The per-module layout gives every test project a <project>/<target-framework>_<runtime> directory.
        var missing = projects.Where(project =>
        {
            var directory = Path.Combine(results, Path.GetFileNameWithoutExtension(project));
            return !Directory.Exists(directory) || !Directory.EnumerateFiles(directory, FilePattern, SearchOption.AllDirectories).Any();
        }).ToArray();
        if (missing.Length != 0)
        {
            throw new InvalidOperationException("No Cobertura report for " + string.Join(", ", missing) + " under " + results + ".");
        }

        // WHY: The check of changed code can run on another host, which has another root and other separators.
        foreach (var report in Find(root, [results]))
        {
            NameByRepositoryPath(root, report);
        }
    }

    /// <summary>
    /// Rewrites <paramref name="file"/> so that each class of a file below <paramref name="root"/> names it by its path in the
    /// repository with <c>/</c> separators. A host with another root or another operating system can then read the report.
    /// </summary>
    /// <exception cref="InvalidDataException">A class has no filename.</exception>
    /// <exception cref="XmlException">The report is not well-formed XML or declares a document type.</exception>
    public static void NameByRepositoryPath(string root, string file)
    {
        var document = Load(file, null);
        var sources = document.Descendants("source").Select(static element => element.Value).ToArray();
        foreach (var entry in document.Descendants("class"))
        {
            var filename = entry.Attribute("filename")?.Value ?? throw new InvalidDataException(file + " has a class without a filename.");
            if (Resolve(filename, sources, root) is { } path)
            {
                entry.SetAttributeValue("filename", path);
            }
        }

        document.Save(file);
    }

    /// <summary>Returns the existing file below <paramref name="root"/> that <paramref name="filename"/> names, by itself or below a source, or <see langword="null"/>.</summary>
    private static string? Resolve(string filename, string[] sources, string root)
    {
        var path = Relative(filename, root);
        return path is not null && File.Exists(Path.Combine(root, path))
            ? path
            : sources.Select(source => Relative(Path.Combine(source, filename), root))
                .FirstOrDefault(candidate => candidate is not null && File.Exists(Path.Combine(root, candidate)));
    }

    private static void ReadInto(
        string root, string file, Func<string, bool> isIncluded, IReadOnlyDictionary<string, string>? hashes, Dictionary<string, Dictionary<int, LineCoverage>> result)
    {
        var document = Load(file, hashes);
        if (document.Root?.Name != "coverage")
        {
            throw new InvalidDataException(file + " is not a Cobertura report: its root element is not coverage.");
        }

        var sources = document.Descendants("source").Select(static element => element.Value).ToArray();
        foreach (var entry in document.Descendants("class"))
        {
            var filename = entry.Attribute("filename")?.Value ?? throw new InvalidDataException(file + " has a class without a filename.");
            var path = Resolve(filename, sources, root);
            if (path is null || !isIncluded(path))
            {
                continue;
            }

            if (!result.TryGetValue(path, out var lines))
            {
                lines = [];
                result.Add(path, lines);
            }

            foreach (var line in entry.Elements("lines").Elements("line"))
            {
                var (number, coverage) = ReadLine(file, line);
                lines.TryGetValue(number, out var previous);
                lines[number] = new LineCoverage(
                    previous.Hit || coverage.Hit, Math.Max(previous.CoveredBranches, coverage.CoveredBranches), Math.Max(previous.Branches, coverage.Branches));
            }
        }
    }

    /// <summary>Loads the report, after checking it against its recorded hash when <paramref name="hashes"/> is supplied.</summary>
    private static XDocument Load(string file, IReadOnlyDictionary<string, string>? hashes)
    {
        using var stream = File.OpenRead(file);
        if (hashes is not null)
        {
            if (Convert.ToHexStringLower(SHA256.HashData(stream)) != hashes[file])
            {
                throw new InvalidDataException("The coverage report " + file + " does not match its evidence. Collect fresh coverage reports.");
            }

            stream.Position = 0;
        }

        using var reader = XmlReader.Create(stream, Settings);
        return XDocument.Load(reader);
    }

    /// <summary>Returns the number of a <c>line</c> element of the report <paramref name="file"/> and the coverage it records.</summary>
    private static (int Number, LineCoverage Coverage) ReadLine(string file, XElement line)
    {
        if (!int.TryParse(line.Attribute("number")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            || !long.TryParse(line.Attribute("hits")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var hits)
            || number == 0)
        {
            throw new InvalidDataException(file + " has a line without a positive number or a nonnegative hit count.");
        }

        var branches = 0;
        var coveredBranches = 0;
        if (string.Equals(line.Attribute("branch")?.Value, "true", StringComparison.OrdinalIgnoreCase))
        {
            var match = Condition().Match(line.Attribute("condition-coverage")?.Value ?? string.Empty);
            if (!match.Success
                || !int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out coveredBranches)
                || !int.TryParse(match.Groups[2].Value, CultureInfo.InvariantCulture, out branches)
                || coveredBranches > branches)
            {
                throw new InvalidDataException(file + " has malformed condition coverage on line " + number.ToString(CultureInfo.InvariantCulture) + ".");
            }
        }

        return (number, new LineCoverage(hits > 0, coveredBranches, branches));
    }

    /// <summary>Returns <paramref name="filename"/> relative to <paramref name="root"/> with <c>/</c> separators, or <see langword="null"/> outside it.</summary>
    public static string? Relative(string filename, string root)
    {
        var relative = Path.GetRelativePath(root, Path.GetFullPath(filename.Replace('\\', '/'), root)).Replace('\\', '/');
        return relative == ".." || relative.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? null : relative;
    }

    [GeneratedRegex(@"\A[0-9]+(?:\.[0-9]+)?% \(([0-9]+)/([0-9]+)\)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Condition();
}
