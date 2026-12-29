namespace SharedKernel.Workstation;

/// <summary>The two ends of a rootless Podman that a client reaches through SSH. A host can be either end, or both.</summary>
/// <param name="server">Optional. The engine of this host.</param>
/// <param name="client">Optional. The connection of this host to an engine.</param>
/// <param name="pipe">Optional. The Windows pipe that offers the engine of <paramref name="client"/> to programs that speak the Docker API.</param>
public sealed class EngineDeclaration(EngineServerDeclaration? server = null, EngineClientDeclaration? client = null, EnginePipeDeclaration? pipe = null)
{
    /// <summary>Gets the engine of this host, or <see langword="null"/>.</summary>
    public EngineServerDeclaration? Server { get; } = server;

    /// <summary>Gets the connection of this host to an engine, or <see langword="null"/>.</summary>
    public EngineClientDeclaration? Client { get; } = client;

    /// <summary>Gets the Windows pipe that offers the engine of <see cref="Client"/>, or <see langword="null"/>.</summary>
    public EnginePipeDeclaration? Pipe { get; } = pipe;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => (Server?.Problem, Client?.Problem, Pipe?.Problem ?? (Pipe is null ? null : EnginePipeDeclaration.ClientProblem(Client))) switch
    {
        ({ } problem, _, _) => $"server.{problem}",
        (_, { } problem, _) => $"client.{problem}",
        (_, _, { } problem) => $"pipe.{problem}",
        _ => null,
    };
}
