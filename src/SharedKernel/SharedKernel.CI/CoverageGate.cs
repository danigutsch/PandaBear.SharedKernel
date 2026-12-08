using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.CI;

/// <summary>
/// Verifies that the tests cover enough of the executable lines and conditions that a change adds, and writes
/// <c>coverage-gate.json</c> whether the check passes, fails, or cannot run.
/// </summary>
internal static class CoverageGate
{
    /// <summary>The default gate evidence path, relative to the root.</summary>
    public const string DefaultOutput = "TestResults/coverage-gate.json";

    private const int MaxConfigurationBytes = 1024 * 1024;

    /// <summary>
    /// Arguments of the comparison, before the revision range. Each option overrides repository configuration that could
    /// hide or move changed lines: external diff drivers, text conversion, binary attributes, colors, path quoting,
    /// prefixes, and context between hunks.
    /// </summary>
    public static readonly string[] DiffArguments =
    [
        "-c", "core.quotePath=false", "diff", "--no-ext-diff", "--no-textconv", "--no-color", "--src-prefix=a/", "--dst-prefix=b/",
        "--unified=0", "--inter-hunk-context=0", "--text", "--find-renames",
    ];

    /// <summary>Arguments that list the tracked files whose working-tree or index content differs from <c>HEAD</c>, one per line.</summary>
    public static readonly string[] StatusArguments = ["status", "--porcelain", "--untracked-files=no", "--ignore-submodules=none"];

    /// <summary>Checks that the working tree matches <c>HEAD</c>, then the symbol evidence, then the coverage of the lines added since <paramref name="baseRevision"/>.
    /// With <paramref name="details"/>, standard output also lists the uncovered changed lines and conditions of each file;
    /// <paramref name="detailsOutput"/>, when set, receives the same detail as JSON.</summary>
    /// <exception cref="InvalidOperationException">The coverage is below the threshold, the evidence does not match, or Git failed.</exception>
    /// <exception cref="InvalidDataException">A report, the diff, or the evidence is invalid, or changed code has no coverage.</exception>
    public static async Task Verify(
        string root,
        string[] reports,
        string baseRevision,
        string symbols,
        string output,
        bool details,
        string? detailsOutput,
        Func<string, string[], string, CancellationToken, Task<string>> run,
        TextWriter standardOutput,
        CancellationToken ct)
    {
        var threshold = 0;
        long covered = 0;
        long total = 0;
        var passed = false;
        string? configurationHash = null;
        string? revision = null;
        string[] parents = [];
        string[] files = [];
        ChangedFileCoverage[]? measured = null;

        // Stays null without coverage.ownership, so the evidence of a repository that does not opt in is unchanged.
        (string Path, int[] Lines)[]? incidental = null;
        string? failure = null;
        try
        {
            // The value reaches git diff, so it cannot be an option. It is checked here, not while parsing, so a caller
            // test can parse a command line whose base is a shell variable.
            if (!ProjectSelectionPlan.IsObjectId(baseRevision))
            {
                throw new InvalidOperationException("--base requires a full hexadecimal Git object ID.");
            }

            var configuration = await CiConfigurationFile.Read(root, ct).ConfigureAwait(false);
            var coverage = configuration.Coverage ?? throw CiConfigurationFile.Invalid("$.coverage is required by the coverage commands.");
            threshold = coverage.ThresholdPercent;
            configurationHash = Convert.ToHexStringLower(SHA256.HashData(await BoundedFile.Read(
                RepositoryPath.Parse(CiConfigurationFile.RelativePath).ResolveUnder(root), MaxConfigurationBytes, CiConfigurationFile.RelativePath, ct).ConfigureAwait(false)));
            revision = (await run("git", ["rev-parse", "HEAD"], root, ct).ConfigureAwait(false)).Trim();
            parents = (await run("git", ["rev-parse", "HEAD^@"], root, ct).ConfigureAwait(false)).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            // The diff covers committed changes, but sources and symbols are read from the working tree, so it must match HEAD.
            var status = await run("git", StatusArguments, root, ct).ConfigureAwait(false);
            var uncommitted = status.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
            if (uncommitted > 0)
            {
                throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The working tree has uncommitted changes to {uncommitted} tracked file(s) (see git status). coverage verify compares the changes committed since --base with source files and symbols read from the working tree, which must match HEAD: commit or stash the changes, rebuild, and record the symbols again."));
            }

            // The symbols decide which uncovered files count as having no executable code, so they are checked first.
            var symbolFiles = await SymbolEvidence.Verify(root, coverage, Path.GetFullPath(symbols, root), revision, ct).ConfigureAwait(false);
            var patch = await run("git", [.. DiffArguments, baseRevision + "...HEAD", "--"], root, ct).ConfigureAwait(false);
            var changes = ChangedLines.Parse(patch, coverage.Includes);
            files = CoberturaReport.Find(root, reports);
            Dictionary<string, Dictionary<int, LineCoverage>> report;
            if (coverage.Ownership is { } ownership)
            {
                (report, incidental) = OwnedReport(root, files, coverage.Includes, ownership, changes);
            }
            else
            {
                report = CoberturaReport.Read(root, files, coverage.Includes);
            }

            var counted = new List<ChangedFileCoverage>();
            foreach (var (path, changedLines) in changes.OrderBy(static change => change.Key, StringComparer.Ordinal))
            {
                if (!report.TryGetValue(path, out var lines))
                {
                    if (PortableSymbols.HasOnlyNonExecutableCode(root, path, symbolFiles))
                    {
                        continue;
                    }

                    throw new InvalidDataException(coverage.Ownership is null
                        ? "The changed source file " + path + " is in no coverage report, and the symbols do not show it without executable code."
                        : "The changed source file " + path + " has no owning test project that reports it, and the symbols do not show it without executable code.");
                }

                var file = ChangedFileCoverage.Measure(path, changedLines, lines);
                counted.Add(file);
                total += file.Total;
                covered += file.Covered;
            }

            // The detail is the same measurement the totals sum, so its counts always add up to the verdict.
            measured = CoverageDetails.Order(counted);
            if (details)
            {
                await CoverageDetails.Print(measured, standardOutput).ConfigureAwait(false);
            }

            passed = total == 0 || covered * 100 >= total * threshold;
            await standardOutput.WriteLineAsync(
                string.Create(CultureInfo.InvariantCulture, $"Coverage: {covered}/{total} changed executable lines and conditions; required {threshold}%.").AsMemory(),
                CancellationToken.None).ConfigureAwait(false);
            if (!passed)
            {
                throw new InvalidOperationException(
                    string.Create(CultureInfo.InvariantCulture, $"Changed-code coverage {covered}/{total} is below the required {threshold}%."));
            }
        }
        catch (Exception exception)
        {
            failure = exception.Message;
            throw;
        }
        finally
        {
            // The evidence is written whether the check passes, fails, or is canceled, so the job can upload it.
            await Write(Path.GetFullPath(output, root), root, passed, threshold, covered, total, revision, parents, baseRevision, configurationHash, files, incidental, failure)
                .ConfigureAwait(false);
            if (detailsOutput is not null)
            {
                await CoverageDetails.Write(Path.GetFullPath(detailsOutput, root), measured, failure).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Merges, for each changed file, the lines of the test projects that own it, and lists the changed lines that only other
    /// test projects hit.
    /// </summary>
    private static (Dictionary<string, Dictionary<int, LineCoverage>> Report, (string Path, int[] Lines)[] Incidental) OwnedReport(
        string root,
        string[] files,
        Func<string, bool> isIncluded,
        CoverageOwnership ownership,
        Dictionary<string, HashSet<int>> changes)
    {
        var byProject = CoberturaReport.ReadByTestProject(root, files, isIncluded);
        var report = new Dictionary<string, Dictionary<int, LineCoverage>>(StringComparer.Ordinal);
        var incidental = new List<(string Path, int[] Lines)>();
        foreach (var (path, changedLines) in changes.OrderBy(static change => change.Key, StringComparer.Ordinal))
        {
            var sourceProject = TestOwnership.SourceProject(root, path);
            Dictionary<int, LineCoverage>? owned = null;
            var others = new HashSet<int>();
            foreach (var (testProject, reports) in byProject.OrderBy(static entry => entry.Key, StringComparer.Ordinal))
            {
                if (!reports.TryGetValue(path, out var lines))
                {
                    continue;
                }

                if (!TestOwnership.Owns(ownership, testProject, path, sourceProject))
                {
                    others.UnionWith(lines.Where(static line => line.Value.Hit).Select(static line => line.Key));
                    continue;
                }

                owned ??= [];
                foreach (var (number, line) in lines)
                {
                    owned.TryGetValue(number, out var previous);
                    owned[number] = new LineCoverage(previous.Hit || line.Hit, Math.Max(previous.CoveredBranches, line.CoveredBranches), Math.Max(previous.Branches, line.Branches));
                }
            }

            if (owned is not null)
            {
                report.Add(path, owned);
            }

            var onlyOthers = changedLines
                .Where(number => others.Contains(number) && !(owned is not null && owned.TryGetValue(number, out var line) && line.Hit))
                .Order()
                .ToArray();
            if (onlyOthers.Length > 0)
            {
                incidental.Add((path, onlyOthers));
            }
        }

        return (report, [.. incidental]);
    }

    private static async Task Write(
        string destination,
        string root,
        bool passed,
        int threshold,
        long covered,
        long total,
        string? revision,
        string[] parents,
        string baseRevision,
        string? configurationHash,
        string[] files,
        (string Path, int[] Lines)[]? incidental,
        string? failure)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteBoolean("passed", passed);
            writer.WriteNumber("thresholdPercent", threshold);
            writer.WriteNumber("covered", covered);
            writer.WriteNumber("total", total);
            writer.WriteString("revision", revision);
            writer.WriteStartArray("parents");
            foreach (var parent in parents)
            {
                writer.WriteStringValue(parent);
            }

            writer.WriteEndArray();
            writer.WriteString("base", baseRevision);
            writer.WriteString("configurationSha256", configurationHash);
            writer.WriteStartArray("reports");
            foreach (var file in files)
            {
                writer.WriteStringValue(Path.GetRelativePath(root, file).Replace('\\', '/'));
            }

            writer.WriteEndArray();
            if (incidental is not null)
            {
                writer.WriteStartArray("incidentalOnly");
                foreach (var (path, lines) in incidental)
                {
                    writer.WriteStartObject();
                    writer.WriteString("path", path);
                    writer.WriteStartArray("lines");
                    foreach (var line in lines)
                    {
                        writer.WriteNumberValue(line);
                    }

                    writer.WriteEndArray();
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
            }

            if (failure is not null)
            {
                writer.WriteString("error", failure);
            }

            writer.WriteEndObject();
        }

        buffer.WriteByte((byte)'\n');
        await File.WriteAllBytesAsync(destination, buffer.ToArray(), CancellationToken.None).ConfigureAwait(false);
    }
}
