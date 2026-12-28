namespace SharedKernel.Secrets;

/// <summary>Which program <see cref="SecretsRepository.Run"/> starts, and which value it gets.</summary>
public sealed record RunSettings
{
    /// <summary>Gets the value to decrypt, as <c>file#key.path</c>. Set this or <see cref="OpenValue"/>, never both.</summary>
    public string? Secret { get; init; }

    /// <summary>Gets the absolute path of an identity file that can decrypt the data key. <see cref="Secret"/> needs it, and it is refused with <see cref="OpenValue"/>.</summary>
    public string? IdentityPath { get; init; }

    /// <summary>
    /// Gets the function that opens the plain value, such as standard input. It is called once, after every check that does not
    /// need the value. One line end after the value is removed. The program does not inherit the stream: its standard input has already ended. The caller
    /// must not pass a terminal, which this library cannot recognize. Whatever the stream holds is the value, also a partial value or an error text of
    /// a command that failed, so check the exit code of such a command first.
    /// </summary>
    public Func<Stream>? OpenValue { get; init; }

    /// <summary>Gets the names of the variables that receive the value.</summary>
    public required IReadOnlyList<string> VariableNames { get; init; }

    /// <summary>Gets the absolute path of the program, without <c>.</c> or <c>..</c>. On Unix no other account than root may be able to change it or a directory above it.</summary>
    public required string Program { get; init; }

    /// <summary>
    /// Gets the absolute root, neither empty nor relative, whose <see cref="SecretsConfigurationFile.RelativePath"/> holds the creation rules, or <see langword="null"/> for the
    /// root of the encrypted files. With one root, whoever can change the encrypted file can also change the rule that it is checked against.
    /// It is refused with <see cref="OpenValue"/>.
    /// </summary>
    public string? RulesRoot { get; init; }

    /// <summary>Gets the arguments of the program.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>Gets the names of further host variables that the program may receive.</summary>
    public IReadOnlyList<string> PassedVariableNames { get; init; } = [];

    /// <summary>Gets the variables of the host. Only those of <see cref="InheritedVariableNames"/> and <see cref="PassedVariableNames"/> reach the program.</summary>
    public IReadOnlyDictionary<string, string> HostEnvironment { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// Gets the names of the host variables that every program receives, so it can find its files, its terminal and its display. <c>PATH</c> keeps
    /// only its absolute directories.
    /// </summary>
    public static IReadOnlyList<string> InheritedVariableNames { get; } =
    [
        "HOME", "USER", "LOGNAME", "PATH", "SHELL", "LANG", "LC_ALL", "LC_CTYPE", "TERM", "COLORTERM", "TMPDIR",
        "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_CACHE_HOME", "XDG_STATE_HOME", "XDG_RUNTIME_DIR", "DISPLAY",
        "WAYLAND_DISPLAY", "DBUS_SESSION_BUS_ADDRESS", "SSL_CERT_FILE", "SSL_CERT_DIR", "DOTNET_ROOT",
    ];
}
