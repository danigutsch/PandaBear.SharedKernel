using System.Text.RegularExpressions;
using SharedKernel.ConfigurationFiles;

namespace SharedKernel.GitHubApp.Tool;

/// <summary>What <c>token --config</c> reads from its JSON file: the scope of the token and the file that receives it.</summary>
/// <param name="Version">The version of the format, which is 1.</param>
/// <param name="Repositories">The names, without owner, of the repositories that the token may reach.</param>
/// <param name="Permissions">The permissions of the token, each <c>read</c>, <c>write</c> or <c>admin</c> by name.</param>
/// <param name="TokenFile">The file that receives the token: an absolute path, or one that starts with <c>~/</c>.</param>
internal sealed partial record TokenSettings(int Version, IReadOnlyList<string> Repositories, IReadOnlyDictionary<string, string> Permissions, string TokenFile)
{
    /// <summary>The most repository names that GitHub accepts in one installation token request.</summary>
    private const int MaxRepositories = 500;

    private bool IsValid => Version == 1
        && Repositories.Count is > 0 and <= MaxRepositories
        && Repositories.All(static name => name is not null && Repository().IsMatch(name))
        && Repositories.Distinct(StringComparer.OrdinalIgnoreCase).Count() == Repositories.Count
        && Permissions.Count > 0
        && Permissions.All(static entry => Permission().IsMatch(entry.Key) && entry.Value is "read" or "write" or "admin");

    /// <summary>Reads the settings of <paramref name="path"/> and checks every value before any of them is used.</summary>
    /// <param name="path">The absolute path of the JSON file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="GitHubAppException">
    /// The file is missing, is reached through a symbolic link, cannot be opened, is not the JSON object of the settings, has
    /// an unknown or a repeated member, or holds a value outside the rules. Its kind is <see cref="GitHubAppFailure.InvalidInput"/>.
    /// </exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    internal static async Task<TokenSettings> Read(string path, CancellationToken cancellationToken)
    {
        if (Path.GetDirectoryName(path) is not { } directory)
        {
            throw Refused(path, "it is not a file.", null);
        }

        TokenSettings settings;
        try
        {
            settings = await JsonConfigurationFile.Read(directory, Path.GetFileName(path), TokenSettingsJsonContext.Default.TokenSettings, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException)
        {
            throw Refused(path, exception.Message, exception);
        }

        return settings.IsValid
            ? settings
            : throw Refused(path, "it must name version 1, 1 to 500 different repositories without their owner, and permissions as name: read, write or admin.", null);
    }

    private static GitHubAppException Refused(string path, string reason, Exception? cause)
    {
        var message = $"The token settings '{path}' are refused: {reason}";
        return cause is null
            ? new GitHubAppException(message) { Failure = GitHubAppFailure.InvalidInput }
            : new GitHubAppException(message, cause) { Failure = GitHubAppFailure.InvalidInput };
    }

    [GeneratedRegex(@"\A[A-Za-z0-9_][A-Za-z0-9._-]{0,99}\z")]
    private static partial Regex Repository();

    [GeneratedRegex(@"\A[a-z][a-z_]{0,63}\z")]
    private static partial Regex Permission();
}
