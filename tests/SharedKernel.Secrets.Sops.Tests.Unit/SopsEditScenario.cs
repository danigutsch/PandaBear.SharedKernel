namespace SharedKernel.Secrets.Sops.Tests.Unit;

/// <summary>A <c>sops edit</c> run against a fake process runner, with the private directory it works in and the cleanup of that directory.</summary>
internal sealed class SopsEditScenario : IDisposable
{
    private SopsEditScenario(Func<ToolRequest, int> attached)
    {
        Runner = FakeToolRunner.Succeeding();
        Runner.Attached = attached;
        Tool = new ProcessSopsTool(Runner, "/usr/local/bin/sops");
    }

    /// <summary>Gets the runner that records the requests.</summary>
    public FakeToolRunner Runner { get; }

    /// <summary>Gets the adapter under test.</summary>
    public ProcessSopsTool Tool { get; }

    /// <summary>Gets the directory that holds the copy of the document while sops edits it.</summary>
    public TemporaryDirectory PrivateDirectory { get; } = new();

    /// <summary>Gets a session whose editor is the test host and whose private directory is <see cref="PrivateDirectory"/>.</summary>
    public SopsEditSession Session => EditSessions.For(PrivateDirectory.Path);

    /// <summary>An edit in which sops exits with <paramref name="exitCode"/> without the editor touching the copy.</summary>
    public static SopsEditScenario ExitingWith(int exitCode) => new(_ => exitCode);

    /// <summary>An edit that runs <paramref name="attached"/> in place of sops and its editor, and returns its exit code.</summary>
    public static SopsEditScenario Running(Func<ToolRequest, int> attached) => new(attached);

    /// <inheritdoc />
    public void Dispose() => PrivateDirectory.Dispose();
}
