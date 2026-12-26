using System.Text.Json.Serialization;

namespace SharedKernel.Workstation;

/// <summary>A server that the SSH client reaches by an alias, and the only host keys that it accepts from it.</summary>
public sealed class SshHost
{
    /// <summary>Gets the name that the user types.</summary>
    public required string Alias { get; init; }

    /// <summary>Gets the ed25519 host keys, each as the Base64 text of a public key line. Another key ends the connection.</summary>
    [JsonPropertyName("ed25519HostKeys")]
    public required IReadOnlyList<string> Ed25519HostKeys { get; init; }

    /// <summary>Gets the name of the keys in the known-hosts file, or <see langword="null"/> for the alias.</summary>
    public string? HostKeyAlias { get; init; }

    /// <summary>Gets the file name of the private key in <c>.ssh</c>, or <see langword="null"/> for the ones that SSH tries by itself.</summary>
    public string? IdentityFile { get; init; }

    /// <summary>Gets the name or the IPv4 address of the server, or <see langword="null"/> for the alias.</summary>
    public string? HostName { get; init; }

    /// <summary>Gets the account on the server, or <see langword="null"/>.</summary>
    public string? User { get; init; }

    /// <summary>Gets the port, or <see langword="null"/>.</summary>
    public int? Port { get; init; }

    /// <summary>Gets the seconds without data after which the client asks for a sign of life, or <see langword="null"/>.</summary>
    public int? ServerAliveInterval { get; init; }

    /// <summary>Gets the number of unanswered requests after which the client disconnects, or <see langword="null"/>.</summary>
    public int? ServerAliveCountMax { get; init; }

    /// <summary>Gets the name of the keys in the known-hosts file, in lower case, as SSH compares it.</summary>
    internal string KeyName => (HostKeyAlias ?? Alias).ToLowerInvariant();

    /// <summary>
    /// Gets why the host is invalid, or <see langword="null"/>. The problem names the property and never its value, because the hosts come
    /// from protected data.
    /// </summary>
    internal string? Problem => this switch
    {
        _ when !SshText.IsToken(Alias) => NotToken("alias"),
        _ when HostKeyAlias is not null && !SshText.IsToken(HostKeyAlias) => NotToken("hostKeyAlias"),
        _ when IdentityFile is not null && (!SshText.IsToken(IdentityFile) || IdentityFile.Contains("..", StringComparison.Ordinal)) => NotToken("identityFile"),
        _ when HostName is not null && !SshText.IsToken(HostName) => NotToken("hostName"),
        _ when User is not null && !SshText.IsToken(User) => NotToken("user"),
        _ when Port is < 1 or > 65535 => "port must be 1 to 65535.",
        _ when ServerAliveInterval < 0 || ServerAliveCountMax < 0 => "serverAliveInterval and serverAliveCountMax must not be negative.",
        _ when Ed25519HostKeys is not { Count: > 0 } || !Ed25519HostKeys.All(SshText.IsEd25519Key) =>
            "ed25519HostKeys must be the Base64 texts of ed25519 public keys, at least one.",
        _ => null,
    };

    /// <summary>
    /// Reads the hosts from <c>{ "version": 1, "hosts": [ ... ] }</c>. The format is strict: an unknown or repeated property is an error.
    /// </summary>
    /// <param name="json">The UTF-8 document.</param>
    /// <returns>The validated hosts. An empty list removes every host that was declared before.</returns>
    /// <exception cref="InvalidOperationException">The document is not valid. The message never quotes it.</exception>
    public static IReadOnlyList<SshHost> ParseDocument(ReadOnlySpan<byte> json)
    {
        var document = ProtectedDocument.Parse(json, "SSH hosts", WorkstationJsonContext.Default.SshHostsDocument, static document => document.Version);
        return SshClientText.Problem(document.Hosts) is { } problem ? throw new InvalidOperationException(problem) : document.Hosts;
    }

    private static string NotToken(string property) =>
        $"{property} must start with a letter or digit and hold only letters, digits, ., _, and -.";
}
