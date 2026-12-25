namespace SharedKernel.CI.Tool.Tests;

/// <summary>A temporary checkout whose workflow files <c>ci verify-workflows</c> reads, with a log of the processes it starts.</summary>
internal sealed class WorkflowPinScenario : IDisposable
{
    /// <summary>A job image in the only accepted form: registry, name, tag and SHA-256 digest.</summary>
    public const string Image = "registry.example.test/team/ci:1.2.3@sha256:" + Digest;

    /// <summary>A second accepted job image, for a matrix with more than one value.</summary>
    public const string OtherImage = "registry.example.test/team/ci:2.0.0@sha256:" + Digest;

    /// <summary>A Forgejo action reference in the only accepted form, without its trailing release comment.</summary>
    public const string Action = "https://forge.example.test/actions/checkout@" + Commit;

    private const string Digest = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";

    private readonly TemporaryDirectory _directory = new();

    /// <summary>Gets the processes that the command started.</summary>
    public ProcessLog Processes { get; } = new();

    /// <summary>Gets the root of the checkout.</summary>
    public string Root => _directory.Path;

    /// <summary>Writes a Forgejo workflow with one job that runs in <paramref name="image"/> and uses <paramref name="action"/>.</summary>
    public WorkflowPinScenario WithForgejoJob(string image = Image, string action = Action + " # v4") =>
        WithFile(".forgejo/workflows/check.yml", $"""
            on: push
            jobs:
              check:
                runs-on: docker
                container: {image}
                steps:
                  - uses: {action}
                  - run: "true"

            """);

    /// <summary>Writes a Forgejo workflow whose job takes its image from a matrix of two entries, as <paramref name="container"/> names it.</summary>
    public WorkflowPinScenario WithMatrixJob(string first, string second, string container = "${{ matrix.node.image }}") =>
        WithFile(".forgejo/workflows/ci.yml", $"""
            on: push
            jobs:
              test:
                runs-on: docker
                strategy:
                  matrix:
                    node:
                      - version: "24"
                        image: {first}
                      - version: "26"
                        image: {second}
                container: {container}
                steps:
                  - run: "true"

            """);

    /// <summary>Writes <paramref name="content"/> to <paramref name="path"/> under the root.</summary>
    public WorkflowPinScenario WithFile(string path, string content)
    {
        var file = Path.Combine(Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
        return this;
    }

    /// <summary>Runs <c>ci verify-workflows</c> with <paramref name="arguments"/> in the checkout.</summary>
    public async Task<CommandRun> Verify(params string[] arguments) =>
        await RepositoryToolInvocation.Run(Root, ["verify-workflows", .. arguments], Processes.Run, TestContext.Current.CancellationToken);

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
