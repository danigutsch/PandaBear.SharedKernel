using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>
/// A fresh clone of a repository in which <c>src/Kept/A.cs</c> was <c>old/Middle.cs</c> and before that <c>old/First.cs</c>,
/// beside <c>src/Other</c>, which an extraction of <c>src/Kept/</c> leaves out.
/// </summary>
internal sealed class ExtractionClone : IDisposable
{
    private const string Identity = "git config user.name Test; git config user.email test@example.invalid; git config commit.gpgsign false";

    private readonly TemporaryDirectory _directory = new();

    private ExtractionClone()
    {
    }

    /// <summary>Gets a value indicating whether the real filter runs on this machine.</summary>
    public static bool HasFilterRepo { get; } = PathExecutableResolver.Default.Find("git-filter-repo") is not null;

    /// <summary>Gets the top level of the clone.</summary>
    public string Root => Path.Join(_directory.Path, "clone");

    /// <summary>Gets the top level of the repository that was cloned.</summary>
    public string Source => Path.Join(_directory.Path, "source");

    /// <summary>Gets the directory of <see cref="UseFakeFilter"/>.</summary>
    public string Tools => Path.Join(_directory.Path, "tools");

    /// <summary>Creates the repository and its clone.</summary>
    public static async Task<ExtractionClone> Create(CancellationToken ct, string cloneOptions = "--no-local", string before = "true")
    {
        var clone = new ExtractionClone();
        await GitWork.Shell(
            clone._directory.Path,
            $"""
            git init -q -b main source && cd source && {Identity}
            {before}
            mkdir -p old src/Other src/Kept
            printf 'one\ntwo\nthree\nfour\n' > old/First.cs; echo other > src/Other/B.cs; git add .; git commit -qm first
            git mv old/First.cs old/Middle.cs; git commit -qm 'second other/repo#'2
            git mv old/Middle.cs src/Kept/A.cs; git commit -qm third
            echo five >> src/Kept/A.cs; git commit -qam 'fourth (#'4')'; echo more >> src/Other/B.cs; git commit -qam fifth
            cd ..; git clone -q {cloneOptions} "file://$PWD/source" clone; cd clone; {Identity}
            """,
            ct);
        return clone;
    }

    /// <summary>Writes a <c>git-filter-repo</c> that rewrites nothing, so the record can be tested where the real one is not installed.</summary>
    public async Task<RepositoryExtraction> UseFakeFilter(CancellationToken ct, string run = "mkdir -p .git/filter-repo; h=$(git rev-parse HEAD); echo \"$h $h\" > .git/filter-repo/commit-map")
    {
        await GitWork.Shell(
            _directory.Path,
            $"""
            mkdir tools; cat > tools/git-filter-repo <<'SCRIPT'
            #!/bin/sh
            if [ "$1" = --version ]; then echo fake; exit 0; fi
            cp "$2" ../kept
            {run}
            SCRIPT
            chmod +x tools/git-filter-repo
            """,
            ct);
        return new RepositoryExtraction(Tools);
    }

    /// <summary>Reads the path list that the fake filter received.</summary>
    public string Kept() => File.ReadAllText(Path.Join(_directory.Path, "kept"));

    /// <summary>Writes a mailmap beside the clone that replaces the identity of its commits, and returns its path.</summary>
    public async Task<string> WriteMailmap(CancellationToken ct)
    {
        var path = Path.Join(_directory.Path, "mailmap");
        await File.WriteAllTextAsync(path, "Public <public@example.invalid> <test@example.invalid>\n", ct);
        return path;
    }

    /// <summary>Runs a script in the clone.</summary>
    public async Task Shell(string script, CancellationToken ct) => await GitWork.Shell(Root, script, ct);

    /// <summary>Runs Git in <paramref name="directory"/> and returns its output.</summary>
    public static async Task<string> Git(string directory, CancellationToken ct, params string[] arguments)
    {
        var output = await new BoundedProcessRunner().Capture(GitStartInfo.Create(directory, arguments), default, 1024 * 1024, 1024 * 1024, ct);
        output.ExitCode.ShouldBe(0, output.StandardError);
        return System.Text.Encoding.UTF8.GetString(output.StandardOutput.Span).Trim();
    }

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
