using System.Diagnostics;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>
/// A repository with three commits and a stand-in scanner that records how it was started and returns a fixed exit code.
/// It never asserts.
/// </summary>
internal sealed class SecretHistoryScenario : IDisposable
{
    private readonly Testing.TemporaryGitRepository _repository = new();
    private readonly int _scannerExitCode;

    private SecretHistoryScenario(int scannerExitCode) => _scannerExitCode = scannerExitCode;

    /// <summary>Gets the first commit.</summary>
    public string First { get; private set; } = string.Empty;

    /// <summary>Gets the commit that is checked out.</summary>
    public string Head { get; private set; } = string.Empty;

    /// <summary>Gets the root of the work tree.</summary>
    public string Root => _repository.RootPath;

    /// <summary>Gets how the scanner was started, or <see langword="null"/> when it was not.</summary>
    public ProcessStartInfo? ScannerStart { get; private set; }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Commits three versions of one file.</summary>
    /// <param name="scannerExitCode">What the stand-in scanner returns: 0 for a clean history and 19 for a finding.</param>
    public static async Task<SecretHistoryScenario> WithScannerExit(int scannerExitCode)
    {
        var scenario = new SecretHistoryScenario(scannerExitCode);
        try
        {
            await scenario._repository.Initialize(Token);
            scenario.First = await scenario.Commit("one");
            await scenario.Commit("two");
            scenario.Head = await scenario.Commit("three");
            return scenario;
        }
        catch
        {
            scenario.Dispose();
            throw;
        }
    }

    /// <summary>Scans a selection of the history with the stand-in scanner.</summary>
    /// <param name="configuration">The scanner configuration, or <see langword="null"/>.</param>
    /// <param name="selection">The selection: <c>full</c>, <c>range</c> or <c>push</c> with two commits.</param>
    public async Task<CommandRun> Scan(string? configuration, params string[] selection)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var scanner = new SecretHistoryScanner("/stand-in/gitleaks", RunScanner) { Configuration = configuration };
        var exitCode = await scanner.Run(Root, selection, output, error, Token);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Scans the whole history when no scanner is installed.</summary>
    public async Task<CommandRun> ScanWithoutScanner()
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exitCode = await new SecretHistoryScanner(null, RunScanner).Run(Root, ["full"], output, error, Token);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Deletes the repository.</summary>
    public void Dispose() => _repository.Dispose();

    private Task<int> RunScanner(ProcessStartInfo start, CancellationToken ct)
    {
        ScannerStart = start;
        return Task.FromResult(_scannerExitCode);
    }

    private async Task<string> Commit(string content)
    {
        _repository.WriteText("notes.txt", content);
        await _repository.RunGit(["add", "--", "notes.txt"], Token);
        await _repository.RunGit(["commit", "--quiet", "--message", content], Token);
        var commit = await _repository.RunGit(["rev-parse", "HEAD"], Token);
        return commit.Trim();
    }
}
