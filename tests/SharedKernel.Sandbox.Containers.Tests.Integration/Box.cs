using SharedKernel.Testing;

namespace SharedKernel.Sandbox.Containers.Tests.Integration;

/// <summary>A sandbox with its own workspace and home directory.</summary>
internal sealed class Box : IDisposable
{
    /// <summary>The image of every command.</summary>
    public const string Image = "docker.io/library/busybox@sha256:5b0da975d434fb4475a57a353c505122dffbe8b066b7414a3a4391e20bc41028";
    private readonly TemporaryDirectory _directory = new();

    /// <summary>Creates the directories.</summary>
    public Box()
    {
        Workspace = Directory.CreateDirectory(Path.Join(_directory.Path, "work")).FullName;
        Home = Directory.CreateDirectory(Path.Join(_directory.Path, "home")).FullName;
    }

    /// <summary>Gets the sandbox.</summary>
    public PodmanSandbox Sandbox { get; init; } = new();

    /// <summary>Gets the workspace on this machine.</summary>
    public string Workspace { get; }

    /// <summary>Gets the home directory on this machine.</summary>
    public string Home { get; }

    /// <summary>Returns a command that runs a shell script.</summary>
    public SandboxCommand Script(string script) => Command("sh", "-c", script);

    /// <summary>Returns a command that runs a shell script and may reach one host through the proxy.</summary>
    public SandboxCommand Restore(string script) => Script(script) with { Access = SandboxAccess.Restore, RestoreHosts = ["packages.example.org"] };

    /// <summary>Returns a command.</summary>
    public SandboxCommand Command(params string[] arguments) => new(Image, arguments, Workspace, Home);

    /// <summary>Downloads the image when it is missing and runs a command.</summary>
    public async Task<SandboxResult> Run(SandboxCommand command, CancellationToken ct)
    {
        await Sandbox.Prepare(command.Image, ct);
        return await Sandbox.Run(command, ct);
    }

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
