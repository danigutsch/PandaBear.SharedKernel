using System.Globalization;
using System.Text.RegularExpressions;
using SharedKernel.DevContainers;

namespace SharedKernel.Sandbox.Containers;

/// <summary>Checks a command and builds the Podman arguments that run it.</summary>
internal static partial class PodmanArguments
{
    /// <summary>The label of every container of the sandbox.</summary>
    public const string Label = "sharedkernel.sandbox";

    /// <summary>The name of the machine that a command sees.</summary>
    public const string HostName = "sandbox";

    private const int MostOutput = 16 * 1024 * 1024;
    private const string HomeDirectory = "/home/agent";
    private const string HomeVariable = "HOME";
    private static readonly string[] ProxyVariables = ["HTTPS_PROXY", "https_proxy", "HTTP_PROXY", "http_proxy"];

    // Podman ends the container itself when the process that started it is gone and nobody else can.
    private static readonly TimeSpan OrphanTime = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MostTime = TimeSpan.FromDays(1);

    /// <summary>Returns the arguments that run a command in a new container.</summary>
    /// <param name="command">The command.</param>
    /// <param name="name">The name of the container.</param>
    /// <param name="hosts">The hosts file of the container.</param>
    /// <param name="proxyPort">The port of the proxy on the loopback of this machine, which a restore command needs.</param>
    /// <returns>The arguments, without the program.</returns>
    /// <exception cref="ArgumentException">The command is not valid.</exception>
    public static IReadOnlyList<string> Run(SandboxCommand command, string name, string hosts, int? proxyPort = null)
    {
        Check(command);
        var (network, home) = command.Access switch
        {
            SandboxAccess.Isolated => ("none", "O"),

            // WHY: No interface but the loopback, and one of its ports leads to the proxy on this machine. So no name resolves and no address is reachable, except through the proxy.
            SandboxAccess.Restore when proxyPort is > 0 and <= 65535 and var port => (ProxyNetwork(port), "rw"),
            SandboxAccess.Restore => throw new ArgumentException("A restore command needs the port of its proxy.", nameof(proxyPort)),

            // WHY: Named, because the settings of the machine can make the network of the host the default. The gateway must not lead to its loopback.
            SandboxAccess.Setup => ("pasta:--no-map-gw", "rw"),
            _ => throw new ArgumentException("The access is unknown.", nameof(command)),
        };
        var limits = command.Limits;
        return
        [
            "--remote=false", "run", "--init", $"--name={name}", $"--label={Label}", "--pull=never", "--log-driver=none",
            "--read-only", "--read-only-tmpfs=false", "--tmpfs=/tmp:rw,nosuid,nodev,mode=1777", "--image-volume=ignore",
            "--cap-drop=all", "--security-opt=no-new-privileges", "--userns=keep-id:uid=1000,gid=1000", "--user=1000:1000", "--http-proxy=false",
            "--no-hosts", $"--volume={hosts}:/etc/hosts:ro", $"--hostname={HostName}",
            Number("--memory", limits.Memory), Number("--memory-swap", limits.Memory), Number("--pids-limit", limits.Processes),
            Number("--timeout", (long)Math.Ceiling((limits.Time + OrphanTime).TotalSeconds)),
            $"--network={network}", $"--volume={command.Workspace}:{SandboxCommand.WorkspacePath}:rw", $"--workdir={SandboxCommand.WorkspacePath}", $"--volume={command.Home}:{HomeDirectory}:{home}",
            .. command.Assets is { } assets ? [$"--volume={assets}:{SandboxCommand.AssetsPath}:ro"] : Array.Empty<string>(),
            $"--env={HomeVariable}={HomeDirectory}", .. command.Variables.Select(static variable => $"--env={variable.Key}={variable.Value}"),
            .. command.Access is SandboxAccess.Restore && proxyPort is { } proxy ? VariablesOfProxy(proxy).Select(static variable => $"--env={variable.Key}={variable.Value}") : [],
            "--entrypoint=", command.Image, .. command.Arguments,
        ];
    }

    /// <summary>Returns the network of a container that reaches one port of the loopback of this machine and nothing else.</summary>
    public static string ProxyNetwork(int proxyPort) => string.Create(CultureInfo.InvariantCulture, $"pasta:--splice-only,-T,{proxyPort}");

    /// <summary>Returns the variables that lead the programs in a container to the proxy on a port of its loopback.</summary>
    public static IReadOnlyDictionary<string, string> VariablesOfProxy(int proxyPort) =>
        ProxyVariables.ToDictionary(static variable => variable, _ => string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{proxyPort}"), StringComparer.Ordinal);

    /// <summary>Returns whether a text is a DNS name that a proxy can have on its list.</summary>
    public static bool IsHostName(string host) => host.Length <= 253 && DnsName().IsMatch(host);

    /// <summary>Checks that every host to reach is a DNS name.</summary>
    /// <exception cref="ArgumentException">One is not.</exception>
    public static void CheckHosts(IEnumerable<string> hosts, string parameter) =>
        Require(hosts.All(IsHostName), "A host to reach is a DNS name such as api.example.org, not an address, and without a port or a wildcard.", parameter);

    /// <summary>Checks that an image is pinned by a digest.</summary>
    /// <exception cref="ArgumentException">It is not.</exception>
    public static void CheckImage(string image) =>
        Require(DevcontainerImageConfiguration.IsDigestPinned(image), "The image must be pinned by a SHA-256 digest.", nameof(image));

    private static void Check(SandboxCommand command)
    {
        CheckImage(command.Image);
        Require(command.Access is SandboxAccess.Restore || command.RestoreHosts.Count == 0, "Only a restore command can have hosts to reach.", nameof(command));
        CheckHosts(command.RestoreHosts, nameof(command));
        Require(command.Access is not SandboxAccess.Restore || !command.Variables.Keys.Any(static name => ProxyVariables.Contains(name, StringComparer.OrdinalIgnoreCase)), "A restore command cannot set the variables of the proxy.", nameof(command));
        Require(command.Arguments.Count > 0 && !string.IsNullOrWhiteSpace(command.Arguments[0]), "The command needs a program.", nameof(command));
        Require(!command.Arguments.Concat(command.Variables.Values).Any(static text => text.Contains('\0', StringComparison.Ordinal)), "Arguments and variables must not have null characters.", nameof(command));
        Require(command.Variables.Keys.All(static name => VariableName().IsMatch(name) && name != HomeVariable), $"A variable needs a plain name, and {HomeVariable} cannot be set.", nameof(command));
        Require(IsPlainDirectory(command.Workspace) && IsPlainDirectory(command.Home) && (command.Assets is null || IsPlainDirectory(command.Assets)), "The workspace, home and assets directories must be absolute paths below the root, without '..', ':', '\\' or control characters.", nameof(command));
        var limits = command.Limits;
        Require(limits is { Memory: > 0, Processes: > 0, Output: > 0 and <= MostOutput, Disk: > 0, FreeDisk: >= 0 } && limits.Time > TimeSpan.Zero && limits.Time <= MostTime, "Every limit must be positive, the free disk space at least zero, the time at most a day, and the output at most 16 MiB.", nameof(command));
    }

    private static bool IsPlainDirectory(string path) =>
        path is ['/', ..] && path.Trim('/').Length > 0 && !path.Split('/').Contains("..") && !path.Any(static character => character is ':' or '\\' || char.IsControl(character));

    private static string Number(string option, long value) => string.Create(CultureInfo.InvariantCulture, $"{option}={value}");

    private static void Require(bool isValid, string problem, string parameter)
    {
        if (!isValid)
        {
            throw new ArgumentException(problem, parameter);
        }
    }

    // WHY: The last label starts with a letter, as every top-level domain does. So no spelling of an address passes as a name.
    [GeneratedRegex(@"\A([A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?\.)+[A-Za-z]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?\z", RegexOptions.CultureInvariant)]
    private static partial Regex DnsName();

    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex VariableName();
}
