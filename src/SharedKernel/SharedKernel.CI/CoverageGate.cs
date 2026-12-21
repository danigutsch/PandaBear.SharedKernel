using System.Globalization;
using System.Security.Cryptography;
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

    /// <summary>Checks that the working tree matches <c>HEAD</c>, then the symbol evidence, then the coverage of the committed sources selected by <paramref name="options"/>.</summary>
    /// <exception cref="InvalidOperationException">The coverage is below the threshold, the evidence does not match, or Git failed.</exception>
    /// <exception cref="InvalidDataException">A report, the diff, or the evidence is invalid, or changed code has no coverage.</exception>
    public static async Task Verify(
        string root,
        string[] reports,
        CoverageVerificationOptions options,
        Func<string, string[], string, CancellationToken, Task<string>> run,
        TextWriter standardOutput,
        CancellationToken ct)
    {
        var baseRevision = options.BaseRevision;
        var threshold = 0;
        long covered = 0;
        long total = 0;
        var passed = false;
        string? configurationHash = null;
        string? revision = null;
        string[] parents = [];
        string[] files = [];
        ChangedFileCoverage[]? measured = null;
        (string Path, int[] Lines)[]? incidental = null;
        string? failure = null;
        try
        {
            // WHY: The value reaches git diff, so it cannot be an option. It is checked here, not while parsing, so a caller
            // test can parse a command line whose base is a shell variable.
            if (baseRevision is not null && !ProjectSelectionPlan.IsObjectId(baseRevision))
            {
                throw new InvalidOperationException("--base requires a full hexadecimal Git object ID.");
            }

            var configuration = await CiConfigurationFile.Read(root, ct).ConfigureAwait(false);
            var coverage = configuration.Coverage ?? throw CiConfigurationFile.Invalid("$.coverage is required by the coverage commands.");
            threshold = coverage.ThresholdPercent;
            configurationHash = Convert.ToHexStringLower(SHA256.HashData(await BoundedFile.Read(
                RepositoryPath.Parse(CiConfigurationFile.RelativePath).ResolveUnder(root), MaxConfigurationBytes, CiConfigurationFile.RelativePath, ct).ConfigureAwait(false)));
            (revision, parents) = await ReadCommit(root, run, ct).ConfigureAwait(false);

            await RequireCommittedTree(root, run, ct).ConfigureAwait(false);

            // WHY: The symbols decide which uncovered files count as having no executable code, so they are checked first.
            var symbolFiles = await SymbolEvidence.Verify(root, coverage, Path.GetFullPath(options.SymbolEvidencePath, root), revision, ct).ConfigureAwait(false);
            var wholeRepository = baseRevision is null;
            var changes = await SelectSources(root, baseRevision, coverage, run, ct).ConfigureAwait(false);
            files = CoberturaReport.Find(root, reports);
            var owned = OwnedCoverageReport.Read(root, files, coverage, changes, wholeRepository);
            incidental = owned.Incidental;
            measured = owned.Measure(root, changes, coverage, symbolFiles, wholeRepository, ref covered, ref total);
            if (options.Details)
            {
                await CoverageDetails.Print(measured, standardOutput, wholeRepository).ConfigureAwait(false);
            }

            passed = total == 0 || covered * 100 >= total * threshold;
            var scope = wholeRepository ? "repository" : "changed";
            await standardOutput.WriteLineAsync(
                string.Create(CultureInfo.InvariantCulture, $"Coverage: {covered}/{total} {scope} executable lines and conditions; required {threshold}%.").AsMemory(),
                CancellationToken.None).ConfigureAwait(false);
            if (!passed)
            {
                throw new InvalidOperationException(
                    string.Create(CultureInfo.InvariantCulture, $"{(wholeRepository ? "Whole-repository" : "Changed-code")} coverage {covered}/{total} is below the required {threshold}%."));
            }
        }
        catch (Exception exception)
        {
            failure = exception.Message;
            throw;
        }
        finally
        {
            // WHY: The evidence is written whether the check passes, fails, or is canceled, so the job can upload it.
            var evidence = new CoverageGateEvidence(passed, threshold, covered, total, revision, parents, baseRevision, configurationHash, files, incidental, failure);
            await evidence.Write(Path.GetFullPath(options.GateEvidencePath, root), root, measured).ConfigureAwait(false);
            if (options.DetailsPath is { } detailsOutput)
            {
                await CoverageDetails.Write(Path.GetFullPath(detailsOutput, root), measured, failure).ConfigureAwait(false);
            }
        }
    }

    private static async Task<Dictionary<string, HashSet<int>>> SelectSources(string root, string? baseRevision, CoverageConfiguration coverage,
        Func<string, string[], string, CancellationToken, Task<string>> run, CancellationToken ct)
    {
        if (baseRevision is not null)
        {
            var patch = await run("git", [.. DiffArguments, baseRevision + "...HEAD", "--"], root, ct).ConfigureAwait(false);
            return ChangedLines.Parse(patch, coverage.Includes);
        }

        var tree = await run("git", ["ls-tree", "-r", "-z", "--name-only", "HEAD", "--"], root, ct).ConfigureAwait(false);
        return tree.Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(coverage.Includes)
            .ToDictionary(static path => path, static _ => new HashSet<int>(), StringComparer.Ordinal);
    }

    /// <summary>Requires that no tracked file differs from <c>HEAD</c>: the diff covers committed changes, but sources and symbols are read from the working tree.</summary>
    /// <exception cref="InvalidOperationException">A tracked file has an uncommitted change.</exception>
    private static async Task RequireCommittedTree(string root, Func<string, string[], string, CancellationToken, Task<string>> run, CancellationToken ct)
    {
        var status = await run("git", StatusArguments, root, ct).ConfigureAwait(false);
        var uncommitted = status.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
        if (uncommitted > 0)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture,
                $"The working tree has uncommitted changes to {uncommitted} tracked file(s) (see git status). The source files and symbols read by coverage verify must match HEAD. Commit or stash the changes, rebuild, and record the symbols again."));
        }
    }

    private static async Task<(string Revision, string[] Parents)> ReadCommit(
        string root, Func<string, string[], string, CancellationToken, Task<string>> run, CancellationToken ct)
    {
        var head = await run("git", ["rev-parse", "HEAD"], root, ct).ConfigureAwait(false);
        var parents = await run("git", ["rev-parse", "HEAD^@"], root, ct).ConfigureAwait(false);
        return (head.Trim(), parents.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }
}
