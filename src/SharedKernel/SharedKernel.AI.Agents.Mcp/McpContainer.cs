using SharedKernel.Sandbox.Containers;

namespace SharedKernel.AI.Agents.Mcp;

/// <summary>
/// A local server that this package runs in a rootless Podman container: without capabilities, with files that it cannot change, with a
/// limit for its memory and its processes, and without network except for the hosts on its list.
/// </summary>
/// <param name="Image">The container image. It must be on this machine already: it is never downloaded.</param>
public sealed record McpContainer(string Image)
{
    /// <summary>The program that runs the container.</summary>
    public const string Program = "podman";

    /// <summary>Gets the command inside the container and its arguments. Empty means the command of the image.</summary>
    public IReadOnlyList<string> Command { get; init; } = [];

    /// <summary>Gets the memory of the container in bytes, without any swap beside it. The default is 1 GiB.</summary>
    public long Memory { get; init; } = 1024L * 1024 * 1024;

    /// <summary>Gets the most processes and threads at one time. The default is 256.</summary>
    public int Processes { get; init; } = 256;

    /// <summary>
    /// Gets the hosts that the server may reach, as DNS names. With none it has no network at all. With some, it reaches port 443 of
    /// exactly these hosts through a <see cref="HostListProxy"/>, and nothing else.
    /// </summary>
    public IReadOnlyList<string> Hosts { get; init; } = [];

    /// <summary>Returns why the container cannot be used, or <see langword="null"/> when it can.</summary>
    /// <returns>The problem, or <see langword="null"/>.</returns>
    public string? Problem()
    {
        if (Image.Length == 0 || Image[0] == '-' || Image.Any(char.IsWhiteSpace))
        {
            return "The container image is one name without spaces, such as ghcr.io/example/server:1.2.";
        }

        if (Command.Any(static word => word.Contains('\0', StringComparison.Ordinal)))
        {
            return "The command of a container has no null characters.";
        }

        if (Memory <= 0 || Processes <= 0)
        {
            return "The memory and the processes of a container are above zero.";
        }

        return Hosts.All(HostListProxy.IsHostName) ? null : "A host that a container may reach is a DNS name such as api.example.org, not an address, and without a port or a wildcard.";
    }

    /// <inheritdoc />
    public bool Equals(McpContainer? other) =>
        other is not null && Image == other.Image && Memory == other.Memory && Processes == other.Processes && Command.SequenceEqual(other.Command) && Hosts.SequenceEqual(other.Hosts);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Image, Memory, Processes, Command.Count, Hosts.Count);

    /// <summary>Returns the arguments of <see cref="Program"/> that run the server.</summary>
    /// <param name="proxy">The proxy for the hosts of the container, or <see langword="null"/> when it has none.</param>
    internal IReadOnlyList<string> Arguments(HostListProxy? proxy) =>
    [
        // WHY: The server reads requests on its input, so the container keeps it open.
        "run", "--rm", "--interactive", "--pull=never", "--read-only", "--cap-drop=all", "--security-opt=no-new-privileges", "--http-proxy=false",

        // WHY: The same value for both means no swap beside the memory.
        FormattableString.Invariant($"--memory={Memory}"), FormattableString.Invariant($"--memory-swap={Memory}"), FormattableString.Invariant($"--pids-limit={Processes}"),
        $"--network={proxy?.PodmanNetwork ?? "none"}",
        .. proxy is null ? [] : proxy.Variables.OrderBy(static variable => variable.Key, StringComparer.Ordinal).Select(static variable => $"--env={variable.Key}={variable.Value}"),
        "--", Image, .. Command,
    ];
}
