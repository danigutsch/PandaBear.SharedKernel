using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>
/// The engine that another account of the same host offers at a Unix socket, for the Docker CLI of the account. A service account can own the engine
/// and let a group use it.
/// </summary>
/// <param name="docker">The absolute path of the Docker CLI.</param>
/// <param name="socketPath">The absolute path of the API socket.</param>
/// <param name="owner">The name of the account that must own the socket.</param>
/// <param name="group">The name of the group that must have the socket.</param>
/// <param name="mode">The exact permissions of the socket as three octal digits, such as <c>660</c>. Other accounts must have none.</param>
/// <param name="composePlugin">The file of the Compose plugin that the CLI must use, as an absolute path or one that starts with <c>~/</c>.</param>
/// <param name="minimumComposeVersion">The oldest version of Compose that is enough, such as <c>2.18</c>.</param>
/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
public sealed class EngineLocalDeclaration(
    string docker, string socketPath, string owner, string group, string mode, string composePlugin, string minimumComposeVersion)
{
    private const string PathRule = "must be an absolute path without control characters.";
    private const string NameRule = "must be a name of letters, digits, ., _, and - that does not start with -.";

    /// <summary>Gets the path of the Docker CLI.</summary>
    public string Docker { get; } = docker ?? throw new ArgumentNullException(nameof(docker));

    /// <summary>Gets the path of the API socket.</summary>
    public string SocketPath { get; } = socketPath ?? throw new ArgumentNullException(nameof(socketPath));

    /// <summary>Gets the account that must own the socket.</summary>
    public string Owner { get; } = owner ?? throw new ArgumentNullException(nameof(owner));

    /// <summary>Gets the group that must have the socket.</summary>
    public string Group { get; } = group ?? throw new ArgumentNullException(nameof(group));

    /// <summary>Gets the exact permissions of the socket.</summary>
    public string Mode { get; } = mode ?? throw new ArgumentNullException(nameof(mode));

    /// <summary>Gets the file of the Compose plugin that the CLI must use.</summary>
    public string ComposePlugin { get; } = composePlugin ?? throw new ArgumentNullException(nameof(composePlugin));

    /// <summary>Gets the oldest version of Compose that is enough.</summary>
    public string MinimumComposeVersion { get; } = minimumComposeVersion ?? throw new ArgumentNullException(nameof(minimumComposeVersion));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !IsUnixPath(Docker) => $"docker {PathRule}",
        _ when !IsUnixPath(SocketPath) => $"socketPath {PathRule}",
        _ when !DeclarationRules.IsName(Owner, "._-") => $"owner {NameRule}",
        _ when !DeclarationRules.IsName(Group, "._-") => $"group {NameRule}",

        // WHY: Whoever can write to the socket controls the engine.
        _ when !IsMode(Mode) => "mode must be three octal digits, of which the first one is not 0 and the last one is 0, such as 660.",
        _ when !IsUnixPath(ComposePlugin.StartsWith("~/", StringComparison.Ordinal) ? ComposePlugin[1..] : ComposePlugin) => "composePlugin must be an absolute path or one that starts with ~/.",
        _ when !IsVersion(MinimumComposeVersion) => "minimumComposeVersion must be a version of two or three numbers, such as 2.18.",
        _ => null,
    };

    private static bool IsUnixPath(string value) => value.StartsWith('/', StringComparison.Ordinal) && DeclarationRules.IsRelativePath(value[1..]);

    private static bool IsMode(string value) => value.Length == 3 && value.All(char.IsAsciiDigit) && value[0] is > '0' and < '8' && value[1] < '8' && value[2] == '0';

    private static bool IsVersion(string value) =>
        value.Split('.') is { Length: 2 or 3 } parts && parts.All(static part => int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _));
}
