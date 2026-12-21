using SharedKernel.Results;
using SharedKernel.Testing;

namespace SharedKernel.Processes.OpenSsh.Tests.Component;

/// <summary>
/// Owns the temporary directory, the scripted controller process runner and the executable map that a pinned SSH test needs.
/// It opens sessions on request and checks nothing about them.
/// </summary>
internal sealed class PinnedSshScenario : IDisposable
{
    private readonly TemporaryDirectory _root = new();

    /// <summary>Creates a scenario whose controller answers every run with exit code 0 and empty output.</summary>
    public PinnedSshScenario()
        : this(string.Empty)
    {
    }

    private PinnedSshScenario(string standardOutput)
    {
        Controller = ScriptedProcessRunner.Returning(new ProcessOutput(0, standardOutput));
        Tools = new ExecutableMap(name => PathOf(name));
    }

    /// <summary>Gets the temporary directory that holds the target's files and the executable names.</summary>
    public TemporaryDirectory Root => _root;

    /// <summary>Gets the scripted runner standing in for the controller's SSH client process.</summary>
    public ScriptedProcessRunner Controller { get; }

    /// <summary>Gets the executables, each named under <see cref="Root"/>.</summary>
    public ExecutableMap Tools { get; }

    /// <summary>Creates a scenario whose controller answers every run with exit code 0 and <paramref name="standardOutput"/>.</summary>
    /// <param name="standardOutput">The output of each controller run.</param>
    /// <returns>The scenario.</returns>
    public static PinnedSshScenario Answering(string standardOutput) => new(standardOutput);

    /// <summary>Gets the path of <paramref name="name"/> inside <see cref="Root"/>.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The path.</returns>
    public string PathOf(string name) => Path.Combine(_root.Path, name);

    /// <summary>Tries to open a session for <paramref name="target"/>.</summary>
    /// <param name="target">The target to pin.</param>
    /// <param name="useSudo">Whether guest commands run through sudo.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The result of opening the session.</returns>
    public async Task<Result<PinnedSshRunner>> Open(SshTarget target, bool useSudo, CancellationToken token) =>
        await PinnedSshRunner.Open(target, Tools, Controller, useSudo, token);

    /// <summary>Opens a session for <paramref name="target"/> and fails when it does not open.</summary>
    /// <param name="target">The target to pin.</param>
    /// <param name="useSudo">Whether guest commands run through sudo.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The open session.</returns>
    public async Task<PinnedSshRunner> Opened(SshTarget target, bool useSudo, CancellationToken token)
    {
        var opened = await Open(target, useSudo, token);
        return opened.ShouldBeSuccess();
    }

    /// <inheritdoc />
    public void Dispose() => _root.Dispose();
}
