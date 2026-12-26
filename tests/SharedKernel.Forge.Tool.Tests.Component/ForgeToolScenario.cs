using System.CommandLine;
using System.Globalization;
using System.Net;
using Microsoft.Extensions.Time.Testing;

namespace SharedKernel.Forge.Tool.Tests.Component;

/// <summary>
/// The real <c>forge</c> command line over a root with a configuration file, a Forgejo instance whose answers the test
/// queues, and a recorder in place of a detached process.
/// </summary>
internal sealed class ForgeToolScenario : IDisposable
{
    /// <summary>The arguments that name the forge and the repository.</summary>
    public static readonly string[] Target = ["--forgejo", "https://forge.example", "--repository", "owner/name"];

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

    private ForgeToolScenario()
    {
    }

    /// <summary>Gets the queued answers of the forge and the requests that were sent.</summary>
    public TestHttpMessageHandler Forgejo { get; } = new();

    /// <summary>Gets or sets the value of <c>FORGEJO_TOKEN</c>; <see langword="null"/> when it is not set.</summary>
    public string? Token { get; set; }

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
    public async Task<CommandRun> Run(params string[] arguments)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var services = new ForgeToolServices(
            () => Forgejo,
            name => name == "FORGEJO_TOKEN" ? Token : null,
            new FakeTimeProvider(),
            (detached, _) =>
            {
                Detached.Add(detached);
                return 4242;
            });
        var exitCode = await ForgeCommandLine
            .Create(Root, services)
            .Parse([.. arguments, .. Target])
            .InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Forgejo.Dispose();
        _repository.Dispose();
    }

    // Queues a list answer that says it is complete, so the pager asks for no second page.
    private void EnqueueListed(string json)
    {
        var response = HttpResponseFactory.Json(json, HttpStatusCode.OK);
        response.Headers.Add("X-Total-Count", "1");
        Forgejo.Enqueue(response);
    }
}
