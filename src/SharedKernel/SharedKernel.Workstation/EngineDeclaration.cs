using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>
/// A rootless Podman engine in a WSL distribution that Windows reaches at the loopback address, only through TLS with a certificate on
/// both sides.
/// </summary>
/// <param name="connection">The name of the Podman connection on Windows.</param>
/// <param name="port">The TCP port at <c>127.0.0.1</c>, 1024 to 65535.</param>
/// <param name="clientName">The common name and DNS name that the certificate of the client has.</param>
/// <param name="distribution">The WSL distribution that runs the engine.</param>
/// <param name="testcontainersUserId">
/// Optional. The numeric account of the engine in the distribution. With it, the client also gets the settings that Testcontainers needs
/// for a rootless engine.
/// </param>
/// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
public sealed class EngineDeclaration(string connection, int port, string clientName, string distribution, uint? testcontainersUserId = null)
{
    private const int MaxNameLength = 64;

    /// <summary>Gets the name of the Podman connection on Windows.</summary>
    public string Connection { get; } = connection ?? throw new ArgumentNullException(nameof(connection));

    /// <summary>Gets the TCP port at <c>127.0.0.1</c>.</summary>
    public int Port { get; } = port;

    /// <summary>Gets the common name and DNS name of the certificate of the client.</summary>
    public string ClientName { get; } = clientName ?? throw new ArgumentNullException(nameof(clientName));

    /// <summary>Gets the WSL distribution that runs the engine.</summary>
    public string Distribution { get; } = distribution ?? throw new ArgumentNullException(nameof(distribution));

    /// <summary>Gets the numeric account of the engine, or <see langword="null"/> without settings for Testcontainers.</summary>
    public uint? TestcontainersUserId { get; } = testcontainersUserId;

    /// <summary>Gets the address of the engine for its clients.</summary>
    internal string Endpoint => string.Create(CultureInfo.InvariantCulture, $"tcp://127.0.0.1:{Port}");

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when Connection.Length > MaxNameLength || !DeclarationRules.IsName(Connection, "._-") =>
            "connection must be a name of at most 64 ASCII letters, digits, ., _, and - that does not start with -.",
        _ when Port is < 1024 or > 65535 => "port must be 1024 to 65535.",

        // WHY: The name becomes a part of the socat option list, where a comma or a colon would start another option.
        _ when ClientName.Length > MaxNameLength || !DeclarationRules.IsName(ClientName, ".-") =>
            "clientName must be a name of at most 64 ASCII letters, digits, ., and - that does not start with -.",
        _ when Distribution.Length > 128 || !DeclarationRules.IsText(Distribution) => "distribution must be visible text of at most 128 characters.",
        _ when TestcontainersUserId is 0 or uint.MaxValue => "testcontainersUserId must be the ID of an ordinary account.",
        _ => null,
    };
}
