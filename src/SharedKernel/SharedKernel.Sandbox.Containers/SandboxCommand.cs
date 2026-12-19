namespace SharedKernel.Sandbox.Containers;

/// <summary>A command to run in a disposable container.</summary>
/// <param name="Image">The container image, pinned by a SHA-256 digest.</param>
/// <param name="Arguments">The program and its arguments, which no shell interprets.</param>
/// <param name="Workspace">The absolute path of the directory that the command works in and may change. It must not hold a <c>.git</c> directory that the host uses.</param>
/// <param name="Home">The absolute path of the directory that the command sees as its home. <see cref="Access"/> decides whether changes are kept.</param>
public sealed record SandboxCommand(string Image, IReadOnlyList<string> Arguments, string Workspace, string Home)
{
    /// <summary>Gets what the command may reach. The default is <see cref="SandboxAccess.Isolated"/>.</summary>
    public SandboxAccess Access { get; init; } = SandboxAccess.Isolated;

    /// <summary>Gets the environment variables to set. They are visible to every process of the same user on the host, so never put a secret in one.</summary>
    public IReadOnlyDictionary<string, string> Variables { get; init; } = new Dictionary<string, string>();

    /// <summary>Gets the limits.</summary>
    public SandboxLimits Limits { get; init; } = new();
}
