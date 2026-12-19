using SharedKernel.Sandbox.Containers;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>A sandbox that gives a prepared result and keeps the commands.</summary>
internal sealed class FakeSandbox(Func<SandboxCommand, SandboxResult> run) : ICommandSandbox
{
    /// <summary>Creates a sandbox whose commands succeed.</summary>
    internal FakeSandbox()
        : this(static _ => Result(0, "done\n"))
    {
    }

    /// <summary>Gets a command without arguments.</summary>
    internal static SandboxCommand Shell { get; } = new("image@sha256:1", ["sh", "-c"], "/srv/work", "/srv/home");

    /// <summary>Gets the commands that ran.</summary>
    internal List<SandboxCommand> Commands { get; } = [];

    /// <summary>Creates a result.</summary>
    internal static SandboxResult Result(int? exitCode, string output, string error = "", bool isShortened = false) =>
        new(exitCode, new SandboxText(output, isShortened), new SandboxText(error, false));

    /// <inheritdoc />
    public Task Prepare(string image, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<SandboxResult> Run(SandboxCommand command, CancellationToken cancellationToken)
    {
        Commands.Add(command);
        return Task.FromResult(run(command));
    }
}
