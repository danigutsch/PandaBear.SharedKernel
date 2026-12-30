namespace SharedKernel.Workstation;

/// <summary>The two ends of a rootless Podman that a client reaches through SSH, or an engine that another account of the host offers. A host can have several of them.</summary>
/// <param name="server">Optional. The engine of this host.</param>
/// <param name="client">Optional. The connection of this host to an engine.</param>
/// <param name="pipe">Optional. The Windows pipe that offers the engine of <paramref name="client"/> to programs that speak the Docker API.</param>
/// <param name="local">Optional. The engine that another account of this host offers at a Unix socket.</param>
public sealed class EngineDeclaration(
    EngineServerDeclaration? server = null, EngineClientDeclaration? client = null, EnginePipeDeclaration? pipe = null, EngineLocalDeclaration? local = null)
{
    /// <summary>Gets the engine of this host, or <see langword="null"/>.</summary>
    public EngineServerDeclaration? Server { get; } = server;

    /// <summary>Gets the connection of this host to an engine, or <see langword="null"/>.</summary>
    public EngineClientDeclaration? Client { get; } = client;

    /// <summary>Gets the Windows pipe that offers the engine of <see cref="Client"/>, or <see langword="null"/>.</summary>
    public EnginePipeDeclaration? Pipe { get; } = pipe;

    /// <summary>Gets the engine that another account of this host offers, or <see langword="null"/>.</summary>
    public EngineLocalDeclaration? Local { get; } = local;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem =>
        Server?.Problem is { } server ? $"server.{server}"
        : Client?.Problem is { } client ? $"client.{client}"
        : (Pipe?.Problem ?? (Pipe is null ? null : EnginePipeDeclaration.ClientProblem(Client))) is { } pipe ? $"pipe.{pipe}"
        : Local?.Problem is { } local ? $"local.{local}"
        : null;
}
