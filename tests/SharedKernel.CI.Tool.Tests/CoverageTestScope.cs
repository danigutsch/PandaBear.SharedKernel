using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>
/// A repository with a coverage policy, a changed <c>src/Core.cs</c> of five added lines, its Cobertura report, and a
/// Release symbol file. Git answers come from <see cref="Patch"/> unless a test runs real Git.
/// </summary>
internal sealed class CoverageTestScope : IDisposable
{
    /// <summary>The 40-character commit hash that the tests pass as the <c>--base</c> option.</summary>
    public const string BaseRevision = "0123456789abcdef0123456789abcdef01234567";

    /// <summary>The 40-character commit hash that the fake <c>git rev-parse HEAD</c> answers.</summary>
    public const string Revision = "89abcdef0123456789abcdef0123456789abcdef";

    /// <summary>The two parent hashes, one per line, that the fake <c>git rev-parse HEAD^@</c> answers.</summary>
    public const string Parents = "1111111111111111111111111111111111111111\n2222222222222222222222222222222222222222\n";

    /// <summary>Writes the coverage policy, the five-line <c>src/Core.cs</c> change, a report with <paramref name="coveredLines"/> of those lines hit, and a placeholder Release symbol file; <paramref name="conditions"/> sets the condition coverage of line 1.</summary>
    public CoverageTestScope(int coveredLines, string? conditions = null)
    {
        Repository.WriteFile(".config/sharedkernel-ci.json", Configuration(80));
        WriteFile("src/Core.cs", "one\ntwo\nthree\nfour\nfive\n");
        Patch = "--- /dev/null\n+++ b/src/Core.cs\n@@ -0,0 +1,5 @@\n+one\n+two\n+three\n+four\n+five\n";
        WriteFile("coverage.xml", Report("src/Core.cs", Enumerable.Range(1, 5).Select(number => (number, number <= coveredLines, number == 1 ? conditions : null))));

        // WHY: Recording requires a Release symbol file; this one is not a portable PDB, so it never exempts a file.
        WriteFile("src/Placeholder/bin/Release/net10.0/Placeholder.pdb", "symbols");
    }

    /// <summary>Gets the temporary repository that holds the files of this scope.</summary>
    public RepositoryTestScope Repository { get; } = new();

    /// <summary>Gets the root directory of <see cref="Repository"/>.</summary>
    public string Root => Repository.Root;

    /// <summary>Gets or sets the output of <c>git diff</c>; <see langword="null"/> makes it fail.</summary>
    public string? Patch { get; set; }

    /// <summary>Gets or sets the repository-relative paths in the committed tree for a whole-repository check.</summary>
    public string[] TrackedFiles { get; set; } = ["src/Core.cs"];

    /// <summary>Gets a new log that answers <c>rev-parse HEAD</c>, <c>rev-parse HEAD^@</c>, and <c>diff</c>.</summary>
    public ProcessLog Processes => new(Answer);

    /// <summary>Returns the default CI configuration with a coverage policy of <c>src/*.cs</c> at <paramref name="threshold"/> percent.</summary>
    public static string Configuration(int threshold) => RepositoryTestScope.DefaultConfiguration.Replace(
        "\"version\": 1,",
        "\"version\": 1,\n  \"coverage\": { \"thresholdPercent\": " + threshold
            + ", \"include\": [\"src/*.cs\"], \"exclude\": [\"*.g.cs\", \"*/obj/*\"], \"symbolDirectories\": [\"src\"] },",
        StringComparison.Ordinal);

    /// <summary>Returns a Cobertura report of one class whose lines are hit or not, with optional condition coverage.</summary>
    public static string Report(string filename, IEnumerable<(int Number, bool Hit, string? Conditions)> lines) =>
        new XDocument(new XElement("coverage", new XElement("packages", new XElement("package", new XElement("classes", new XElement("class",
            new XAttribute("filename", filename),
            new XElement("lines", lines.Select(static line =>
            {
                var element = new XElement("line", new XAttribute("number", line.Number), new XAttribute("hits", line.Hit ? 1 : 0));
                if (line.Conditions is not null)
                {
                    element.Add(new XAttribute("branch", "true"), new XAttribute("condition-coverage", line.Conditions));
                }

                return element;
            })))))))).ToString();

    private Task<string> Answer(string fileName, string[] arguments, CancellationToken ct) => arguments switch
    {
        ["rev-parse", "HEAD"] => Task.FromResult(Revision + "\n"),
        ["rev-parse", "HEAD^@"] => Task.FromResult(Parents),
        ["ls-tree", "-r", "-z", "--name-only", "HEAD", "--"] => Task.FromResult(string.Join('\0', TrackedFiles) + '\0'),
        _ when !arguments.Contains("diff") => Task.FromResult(string.Empty),
        _ when Patch is null => Task.FromException<string>(new InvalidOperationException("Command failed (128): git diff")),
        _ => Task.FromResult(Patch),
    };

    /// <summary>Writes <paramref name="content"/> to <paramref name="path"/> relative to the repository root, creating missing directories.</summary>
    public void WriteFile(string path, string content) => Repository.WriteFile(path, content);

    /// <summary>Returns the text of <paramref name="path"/> relative to the repository root.</summary>
    public string ReadFile(string path) => File.ReadAllText(Path.Combine(Root, path));

    /// <summary>Runs <c>coverage record-symbols</c> as the setup of a verification.</summary>
    /// <exception cref="InvalidOperationException">The symbols could not be recorded.</exception>
    public async Task RecordSymbols(ProcessLog processes)
    {
        var run = await RepositoryToolInvocation.Run(Root, ["coverage", "record-symbols"], processes.Run, TestContext.Current.CancellationToken);
        if (run.ExitCode != 0)
        {
            throw new InvalidOperationException("coverage record-symbols failed: " + run.Error);
        }
    }

    /// <summary>Reads the receipt that <c>coverage verify</c> wrote.</summary>
    public JsonDocument ReadReceipt() => JsonDocument.Parse(ReadFile("TestResults/coverage-gate.json"));

    /// <summary>Records the symbols, then verifies <c>coverage.xml</c> against <see cref="BaseRevision"/>, both with <see cref="Processes"/>.</summary>
    public async Task<CommandRun> RecordAndVerify(params string[] reports)
    {
        var processes = Processes;
        await RecordSymbols(processes);
        return await Verify(processes, reports);
    }

    /// <summary>Records the symbols, then verifies the given reports, or <c>coverage.xml</c> when none is given, with the extra <paramref name="options"/> of <c>coverage verify</c>.</summary>
    public async Task<CommandRun> RecordAndVerifyWithOptions(string[] options, params string[] reports)
    {
        var processes = Processes;
        await RecordSymbols(processes);
        return await RepositoryToolInvocation.Run(
            Root,
            ["coverage", "verify", .. (reports.Length == 0 ? ["coverage.xml"] : reports).SelectMany(static report => new[] { "--report", report }),
                "--base", BaseRevision, "--symbols", "TestResults/symbol-evidence.json", .. options],
            processes.Run,
            TestContext.Current.CancellationToken);
    }

    /// <summary>Records the Release symbols and verifies all selected committed sources from the per-project reports.</summary>
    public async Task<CommandRun> RecordAndVerifyRepository()
    {
        var processes = Processes;
        var ct = TestContext.Current.CancellationToken;
        await RecordSymbols(processes);
        return await RepositoryToolInvocation.Run(Root,
            ["coverage", "verify", "--whole-repository", "--report", "results", "--symbols", "TestResults/symbol-evidence.json", "--details-output", "TestResults/full-details.json"],
            processes.Run, ct);
    }

    /// <summary>Runs <c>coverage verify</c> with <paramref name="processes"/> against the given report paths, or <c>coverage.xml</c> when none is given, using <see cref="BaseRevision"/> and the recorded symbol evidence.</summary>
    public async Task<CommandRun> Verify(ProcessLog processes, params string[] reports) =>
        await RepositoryToolInvocation.Run(
            Root,
            ["coverage", "verify", .. (reports.Length == 0 ? ["coverage.xml"] : reports).SelectMany(static report => new[] { "--report", report }),
                "--base", BaseRevision, "--symbols", "TestResults/symbol-evidence.json"],
            processes.Run,
            TestContext.Current.CancellationToken);

    /// <summary>Runs local staged measurement with the given reports, or <c>coverage.xml</c> when none is given.</summary>
    public async Task<CommandRun> MeasureStaged(ProcessLog processes, params string[] reports) =>
        await RepositoryToolInvocation.Run(
            Root,
            ["coverage", "measure-staged", .. (reports.Length == 0 ? ["coverage.xml"] : reports).SelectMany(static report => new[] { "--report", report })],
            processes.Run,
            TestContext.Current.CancellationToken);

    /// <summary>
    /// Writes <c>src/Core.cs</c>, its change, an empty report, and a portable PDB at
    /// <c>src/bin/Release/net10.0/Core.pdb</c> that names the file as the scenario requires.
    /// </summary>
    public void WriteSymbols(string scenario)
    {
        var source = scenario == "constant-symbols"
            ? "public static class Values { public const int Value = 1; }\n"
            : "public interface IValue { int Value { get; } }\n";
        WriteFile("src/Core.cs", source);
        WriteFile("coverage.xml", "<coverage><packages /></coverage>");
        Patch = "--- /dev/null\n+++ b/src/Core.cs\n@@ -0,0 +1 @@\n+" + source;
        var metadata = new MetadataBuilder();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(scenario == "stale-symbols" ? "old" : source));
        var name = scenario == "absolute-symbols" ? Path.Combine(Root, "src/Core.cs") : "/_/src/Core.cs";
        var algorithm = scenario == "unsupported-hash" ? Guid.Empty : new Guid("8829d00f-11b8-4213-878b-770e8597ac16");
        var document = metadata.AddDocument(metadata.GetOrAddDocumentName(name), metadata.GetOrAddGuid(algorithm), metadata.GetOrAddBlob(hash), default);
        var sequence = new BlobBuilder();
        var executable = scenario is "executable-symbols" or "generated-symbols" or "unmarked-symbols" or "mismatched-symbols";
        if (executable)
        {
            sequence.WriteBytes(new byte[] { 0, 0, 0, 1, 1, 1 });
        }

        metadata.AddMethodDebugInformation(document, metadata.GetOrAddBlob(sequence));
        var counts = new int[64];
        counts[(int)TableIndex.MethodDef] = 1;
        var blob = new BlobBuilder();
        var pdb = new PortablePdbBuilder(metadata, ImmutableArray.Create(counts), default);
        var pdbId = pdb.Serialize(blob);
        WriteFile("src/bin/Release/net10.0/Core.pdb", string.Empty);
        File.WriteAllBytes(Path.Combine(Root, "src/bin/Release/net10.0/Core.pdb"), blob.ToArray());
        if (scenario is "generated-symbols" or "unmarked-symbols" or "mismatched-symbols")
        {
            var id = scenario == "mismatched-symbols" ? new BlobContentId(Guid.NewGuid(), 1) : pdbId;
            File.WriteAllBytes(Path.Combine(Root, "src/bin/Release/net10.0/Core.dll"), GeneratedMethodAssembly.Build(id, scenario != "unmarked-symbols"));
        }
    }

    /// <inheritdoc />
    public void Dispose() => Repository.Dispose();
}
