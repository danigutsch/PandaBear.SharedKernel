namespace SharedKernel.Workstation;

/// <summary>
/// The named pipe of a Windows account that offers the engine of a WSL distribution of the same host to programs that speak the Docker API. It
/// uses the account, the address, the socket, and the identity file of the <see cref="EngineClientDeclaration"/> beside it.
/// </summary>
/// <param name="distribution">The WSL distribution with the engine: letters, digits, <c>.</c>, <c>_</c>, and <c>-</c>.</param>
/// <param name="name">
/// The name of the pipe: letters, digits, <c>.</c>, <c>_</c>, and <c>-</c>. The Docker CLI and Testcontainers find <c>docker_engine</c> without a
/// setting.
/// </param>
/// <param name="retiredDockerHosts">
/// Optional. The exact former values of the user variable <c>DOCKER_HOST</c>, which are removed. Any other value stops the step.
/// </param>
/// <exception cref="ArgumentNullException"><paramref name="distribution"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
public sealed class EnginePipeDeclaration(string distribution, string name = EnginePipeDeclaration.DefaultName, IReadOnlyList<string>? retiredDockerHosts = null)
{
    /// <summary>The name that clients use without <c>DOCKER_HOST</c>.</summary>
    internal const string DefaultName = "docker_engine";

    private const int MaxNameLength = 64;
    private const string Punctuation = "._-";

    /// <summary>Gets the WSL distribution with the engine.</summary>
    public string Distribution { get; } = distribution ?? throw new ArgumentNullException(nameof(distribution));

    /// <summary>Gets the name of the pipe.</summary>
    public string Name { get; } = name ?? throw new ArgumentNullException(nameof(name));

    /// <summary>Gets the former values of <c>DOCKER_HOST</c> that are removed.</summary>
    public IReadOnlyList<string> RetiredDockerHosts { get; } = retiredDockerHosts ?? [];

    /// <summary>
    /// Gets the needed value of <c>DOCKER_HOST</c>, or <see langword="null"/> for the default name, which needs none. No spelling works for every client: Testcontainers for .NET 4.17.0 refuses
    /// <c>npipe:////./pipe/</c>, and the Docker CLI opens the text after <c>npipe://</c>, so it needs that form. The variable is for
    /// Testcontainers, because the Docker CLI can take <c>--host</c>.
    /// </summary>
    internal string? DockerHost => Name == DefaultName ? null : $"npipe://./pipe/{Name}";

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        // WHY: Two programs, Windows and wsl.exe, take the command line apart. A name of these characters means the same to both.
        _ when !IsName(Distribution) => $"distribution must be {NameRule}",
        _ when !IsName(Name) => $"name must be {NameRule}",
        _ => DeclarationRules.Entries(RetiredDockerHosts, "retiredDockerHosts", "visible text", DeclarationRules.IsText),
    };

    private static string NameRule => "a name of at most 64 ASCII letters, digits, ., _, and - that does not start with -.";

    /// <summary>Reports whether a value of <c>DOCKER_HOST</c> may stay: it names a pipe that needs the variable, in one of the two spellings.</summary>
    internal bool IsDockerHost(string value) =>
        DockerHost is { } needed
        && (value.Equals(needed, StringComparison.OrdinalIgnoreCase) || value.Equals($"npipe:////./pipe/{Name}", StringComparison.OrdinalIgnoreCase));

    /// <summary>Returns why the pipe cannot use a client, or <see langword="null"/>.</summary>
    /// <param name="client">The client beside the pipe.</param>
    internal static string? ClientProblem(EngineClientDeclaration? client) => client switch
    {
        null => "distribution needs engine.client, whose account, address, socket, and identity file the pipe uses.",
        { Host: not ("127.0.0.1" or "::1") } => "distribution is on this host, so engine.client.host must be 127.0.0.1 or ::1.",
        { User: "root" } => "distribution must not run the engine as root, so engine.client.user must be another account.",
        _ => null,
    };

    private static bool IsName(string value) => value.Length <= MaxNameLength && DeclarationRules.IsName(value, Punctuation);
}
