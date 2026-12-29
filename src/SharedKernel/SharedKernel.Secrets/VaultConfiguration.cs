using SharedKernel.ConfigurationFiles;
using SharedKernel.Packages;

namespace SharedKernel.Secrets;

/// <summary>
/// The file <c>.config/sharedkernel-vault.json</c>: the program that reads the password vault of the account, with the commands of rbw. It is
/// strict JSON with <c>"version": 1</c>; errors name the file and the JSON path of the problem and never repeat a value.
/// </summary>
/// <param name="Version">The format version; only <c>1</c> is supported.</param>
/// <param name="Program">The path of the program, absolute or below <c>~/</c>, with <c>/</c> separators.</param>
/// <param name="Distribution">
/// On Windows, the distribution of the Windows Subsystem for Linux that has the program. <c>~/</c> is then the home directory of its default
/// user. <see langword="null"/> on every other system.
/// </param>
public sealed record VaultConfiguration(int Version, string Program, string? Distribution = null)
{
    /// <summary>The configuration path relative to the repository root.</summary>
    public const string RelativePath = ".config/sharedkernel-vault.json";

    private const int MaxLength = 1024;
    private const string PunctuationOfNames = "-_. ";

    /// <summary>
    /// Reads the configuration. Only the running account or root may be able to change the file or a directory above it, because the program
    /// gets to know every secret that is read. The rules are those of <see cref="SecretsConfigurationFile.ReadTrusted"/>.
    /// </summary>
    /// <param name="root">The absolute repository root. Except on Windows, its path must not lead through a symbolic link.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// Another account can change the file or a directory above it, a symbolic link is on the path, or the file is missing, larger than 1 MiB, or
    /// not a valid configuration of version 1.
    /// </exception>
    /// <exception cref="IOException">The file or a directory cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    public static async Task<VaultConfiguration> ReadTrusted(string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        var content = await RepositoryFile.ReadConfiguration(
            root, RelativePath, $"{RelativePath} names the program that reads the vault", checksWindows: true, cancellationToken).ConfigureAwait(false);
        var configuration = JsonConfigurationFile.Parse(content, RelativePath, VaultConfigurationJsonContext.Default.VaultConfiguration);
        return configuration.Problem is { } problem
            ? throw new InvalidOperationException($"{RelativePath}: $.{problem}")
            : configuration;
    }

    /// <summary>Gets the first problem of the configuration, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when Version != 1 => "version must be 1.",

        // WHY: A name would run whatever the PATH of the caller finds first, and that program gets to know the secrets.
        _ when !IsProgram(Program) => "program must be an absolute path or start with ~/, with / separators and without quotes, backslashes, :, = and dot segments.",
        _ when Distribution is not null && !IsDistribution(Distribution) =>
            "distribution must have 1 to 128 letters, digits, spaces, or -_. characters, and start with a letter or digit.",
        _ => null,
    };

    /// <summary>Reports whether a value is the path of a program that is also safe in the search path and in a Windows command line.</summary>
    internal static bool IsProgram(string? value) => value is { Length: > 1 and <= MaxLength }
        && (value[0] == '/' || value.StartsWith("~/", StringComparison.Ordinal))
        && value[^1] != '/'
        && !value.Any(char.IsControl)
        && value.AsSpan().IndexOfAny("\"'\\:=") < 0
        && !value.Split('/').Any(static part => part is "." or "..");

    private static bool IsDistribution(string value) => value is { Length: > 0 and <= 128 }
        && char.IsAsciiLetterOrDigit(value[0])
        && value.All(static character => char.IsAsciiLetterOrDigit(character) || PunctuationOfNames.Contains(character, StringComparison.Ordinal));
}
