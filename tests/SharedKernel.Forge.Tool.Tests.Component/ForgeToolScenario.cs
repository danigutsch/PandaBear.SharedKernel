using System.CommandLine;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.Extensions.Time.Testing;
using SharedKernel.Processes;

namespace SharedKernel.Forge.Tool.Tests.Component;

/// <summary>
/// The real <c>forge</c> command line over a root with a configuration file, a Forgejo instance whose answers the test
/// queues, a recorder in place of a detached process, and the answer of <c>git credential fill</c> that the test gives.
/// </summary>
internal sealed class ForgeToolScenario : IDisposable
{
    /// <summary>The arguments that name the forge and the repository.</summary>
    public static readonly string[] Target = ["--forge", "https://forge.example", "--repository", "owner/name"];

    private const string Policy = """
        {
          "version": 1,
          "remote": "origin",
          "trunk": "main",
          "candidatePrefix": "train/candidate-",
          "batchSize": 4,
          "batchWaitSeconds": 300,
          "firstTypes": ["fix"],
          "mergeStyle": "merge",
          "candidateMergeStyle": "fast-forward-only",
          "requireUpToDate": true,
          "acceptBranchless": false
        }
        """;

    private readonly TemporaryGitRepository _repository = new();
    private bool _realCredential;

    private ForgeToolScenario()
    {
    }

    /// <summary>Gets the queued answers of the forge and the requests that were sent.</summary>
    public TestHttpMessageHandler Forgejo { get; } = new();

    /// <summary>Gets or sets the value of <c>FORGEJO_TOKEN</c>; <see langword="null"/> when it is not set.</summary>
    public string? Token { get; set; }

    /// <summary>
    /// Gets or sets what <c>git credential fill</c> prints; <see langword="null"/> when git has no credential and exits
    /// with a failure.
    /// </summary>
    public string? Credential { get; set; }

    /// <summary>Gets or sets what standard input holds; <see langword="null"/> when it is a terminal.</summary>
    public string? Input { get; set; }

    /// <summary>Gets each start of <c>git credential fill</c> with what it was given on standard input.</summary>
    public List<(ProcessStartInfo Start, string Input)> CredentialQueries { get; } = [];

    /// <summary>Gets the arguments of each train that was started detached.</summary>
    public List<IReadOnlyList<string>> Detached { get; } = [];

    /// <summary>Gets the root, which is a Git repository.</summary>
    public string Root => _repository.RootPath;

    /// <summary>Creates a root that is a Git repository with the configuration file.</summary>
    public static async Task<ForgeToolScenario> Configured(CancellationToken cancellationToken)
    {
        var scenario = new ForgeToolScenario();
        await scenario._repository.Initialize(cancellationToken);
        scenario._repository.WriteText(".config/sharedkernel-forge.json", Policy);
        return scenario;
    }

    /// <summary>Makes <paramref name="url"/> the address of the remote <c>origin</c>, which the configuration names.</summary>
    public async Task CloneOf(string url) => await _repository.RunGit(["remote", "add", "origin", url], TestContext.Current.CancellationToken);

    /// <summary>
    /// Gives the clone a credential helper of its own that answers a user name and <paramref name="password"/>, both of which git
    /// asks for, and lets the real
    /// <c>git credential fill</c> run. An empty first value drops every helper of the machine.
    /// </summary>
    public async Task WithCredentialHelper(string password)
    {
        await _repository.RunGit(["config", "credential.helper", string.Empty], TestContext.Current.CancellationToken);
        await _repository.RunGit(["config", "--add", "credential.helper", $"!f() {{ test \"$1\" = get && echo username=someone && echo password={password}; }}; f"], TestContext.Current.CancellationToken);
        _realCredential = true;
    }

    /// <summary>Removes the configuration file.</summary>
    public void RemoveConfiguration() => File.Delete(Path.Combine(Root, ".config", "sharedkernel-forge.json"));

    /// <summary>
    /// Queues what one reading of the queue asks for when one pull request onto <c>main</c> is open: the list, the trunk,
    /// the checks of the head, and the distance to the trunk.
    /// </summary>
    public void EnqueueOneGreenPullRequest(long number, string title = "feat: change")
    {
        EnqueueListed($$"""[{ "number": {{number.ToString(CultureInfo.InvariantCulture)}}, "title": {{System.Text.Json.JsonSerializer.Serialize(title, StringJson.Default.String)}}, "body": "", "mergeable": true, "head": { "ref": "feat/a", "sha": "abc", "repo_id": 1 }, "base": { "ref": "main", "sha": "def", "repo_id": 1 } }]""");
        Forgejo.EnqueueJson(HttpStatusCode.OK, """{ "name": "main", "commit": { "id": "def" }, "enable_status_check": true, "status_check_contexts": ["check"] }""");
        EnqueueListed("""{ "state": "success", "statuses": [{ "context": "check", "status": "success", "target_url": null }] }""");
        Forgejo.EnqueueJson(HttpStatusCode.OK, """{ "total_commits": 0 }""");
    }

    /// <summary>Runs the command line in the root with the arguments that name the forge appended.</summary>
    public async Task<CommandRun> Run(params string[] arguments) => await RunInClone([.. arguments, .. Target]);

    /// <summary>Runs the command line in the root with only <paramref name="arguments"/>, so the clone names the forge.</summary>
    public async Task<CommandRun> RunInClone(params string[] arguments)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        using var input = Input is null ? null : new StringReader(Input);
        var services = new ForgeToolServices(
            () => Forgejo,
            name => name == "FORGEJO_TOKEN" ? Token : null,
            new FakeTimeProvider(),
            (detached, _) =>
            {
                Detached.Add(detached);
                return 4242;
            },
            AskGit,
            input);
        var exitCode = await ForgeCommandLine
            .Create(Root, services)
            .Parse(arguments)
            .InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Forgejo.Dispose();
        _repository.Dispose();
    }

    // Only the credential query is replaced; every other git call, such as reading the remote, is the real one.
    private async Task<CapturedProcessOutput> AskGit(ProcessStartInfo start, ReadOnlyMemory<byte> input, CancellationToken cancellationToken)
    {
        if (_realCredential || !start.ArgumentList.Contains("credential"))
        {
            return await ForgeToolServices.CreateDefault().AskGit(start, input, cancellationToken);
        }

        CredentialQueries.Add((start, Encoding.UTF8.GetString(input.Span)));
        return Credential is null
            ? new CapturedProcessOutput(128, ReadOnlyMemory<byte>.Empty, "fatal: could not read Password: terminal prompts disabled")
            : new CapturedProcessOutput(0, Encoding.UTF8.GetBytes(Credential), string.Empty);
    }

    // Queues a list answer that says it is complete, so the pager asks for no second page.
    private void EnqueueListed(string json)
    {
        var response = HttpResponseFactory.Json(json, HttpStatusCode.OK);
        response.Headers.Add("X-Total-Count", "1");
        Forgejo.Enqueue(response);
    }
}
