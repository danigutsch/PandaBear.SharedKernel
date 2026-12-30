using System.Globalization;
using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.GitHubApp;

/// <summary>
/// The two files that hold a GitHub App's credentials in one directory: <c>github-app.pem</c>, the private key, and
/// <c>github-app.json</c>, which names the App and the installation. The directory is created with mode 0700 and each
/// file with mode 0600, and a file is published whole or not at all. An existing directory is used only when it is the
/// owner's alone and no symbolic link; on Windows, the access control list stands in for the mode.
/// </summary>
public sealed partial class CredentialFiles
{
    /// <summary>The name of the private key file.</summary>
    public const string KeyFileName = "github-app.pem";

    /// <summary>The name of the file that holds the App and installation ids.</summary>
    public const string SettingsFileName = "github-app.json";

    private const UnixFileMode DirectoryMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>Creates the credential files of <paramref name="directory"/>.</summary>
    /// <param name="directory">The directory that holds, or will hold, the two files.</param>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is <see langword="null"/>, empty, or white space.</exception>
    public CredentialFiles(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        Directory = Path.GetFullPath(directory);
        KeyPath = Path.Combine(Directory, KeyFileName);
        SettingsPath = Path.Combine(Directory, SettingsFileName);
    }

    /// <summary>Gets the absolute directory.</summary>
    public string Directory { get; }

    /// <summary>Gets the path of the private key file.</summary>
    public string KeyPath { get; }

    /// <summary>Gets the path of the settings file.</summary>
    public string SettingsPath { get; }

    /// <summary>Reads a private key file, such as the one downloaded when the App was created, up to 16 KiB.</summary>
    /// <param name="path">The path of the PEM file.</param>
    /// <returns>The PEM text. Pass it to <see cref="Plan"/> or <see cref="Install"/>; never print it.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty, or white space.</exception>
    /// <exception cref="GitHubAppException">The file does not exist or is too large.</exception>
    public static string ReadKeyFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return GitHubAppKey.ReadFile(path);
    }

    /// <summary>Checks what <see cref="Install"/> would write, and describes it, without writing anything.</summary>
    /// <param name="credentials">The App and installation ids, which must be positive.</param>
    /// <param name="privateKeyPem">The private key as PEM text.</param>
    /// <param name="overwrite">Whether existing files may be replaced.</param>
    /// <returns>One line for each directory or file that would be created or replaced.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException">An id is not positive, the key is not an RSA private key, the directory is a symbolic link or lets group or others in, or a file exists and <paramref name="overwrite"/> is <see langword="false"/>.</exception>
    public IReadOnlyList<string> Plan(AppCredentials credentials, string privateKeyPem, bool overwrite)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        ArgumentNullException.ThrowIfNull(privateKeyPem);
        if (credentials.AppId <= 0 || credentials.InstallationId <= 0)
        {
            throw new GitHubAppException("The App id and the installation id must be positive integers.") { Failure = GitHubAppFailure.InvalidInput };
        }

        GitHubAppKey.Parse(privateKeyPem).Dispose();
        RequireOwnerOnlyDirectory();
        var existing = new[] { KeyPath, SettingsPath }.FirstOrDefault(static path => File.Exists(path));
        if (existing is not null && !overwrite)
        {
            throw new GitHubAppException($"'{existing}' already exists and replacing it was not requested.") { Failure = GitHubAppFailure.InvalidInput };
        }

        var lines = new List<string>();
        if (!System.IO.Directory.Exists(Directory))
        {
            lines.Add($"create directory {Directory} with mode 0700");
        }

        lines.Add($"write {KeyPath} with mode 0600");
        lines.Add($"write {SettingsPath} with mode 0600");
        return lines;
    }

    /// <summary>
    /// Writes both files. Each is staged under a name that nothing else uses and published whole, and a failure of the
    /// second leaves no key that the first created.
    /// </summary>
    /// <param name="credentials">The App and installation ids, which must be positive.</param>
    /// <param name="privateKeyPem">The private key as PEM text.</param>
    /// <param name="overwrite">Whether existing files may be replaced.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException">As <see cref="Plan"/>.</exception>
    /// <exception cref="IOException">A file cannot be written.</exception>
    public void Install(AppCredentials credentials, string privateKeyPem, bool overwrite)
    {
        _ = Plan(credentials, privateKeyPem, overwrite);
        CreateOwnerOnlyDirectory(Directory);

        var keyExisted = File.Exists(KeyPath);
        SecureFile.WriteAllText(KeyPath, privateKeyPem, overwrite);
        try
        {
            SecureFile.WriteAllText(SettingsPath, SettingsJson(credentials), overwrite);
        }
        catch
        {
            if (!keyExisted)
            {
                File.Delete(KeyPath);
            }

            throw;
        }
    }

    /// <summary>Reads both files from a directory that is the owner's alone and no symbolic link.</summary>
    /// <returns>The identity, which the caller disposes.</returns>
    /// <exception cref="GitHubAppException">The directory is a symbolic link or lets group or others in, a file is missing, the settings are malformed, or the key is not an RSA private key.</exception>
    public AppIdentity Load()
    {
        RequireOwnerOnlyDirectory();
        var credentials = ReadSettings();
        return new AppIdentity(credentials, GitHubAppKey.Parse(GitHubAppKey.ReadFile(KeyPath)));
    }

    /// <summary>Refuses a directory that is a symbolic link, or that exists with a permission for group or others. A missing one is created later.</summary>
    private void RequireOwnerOnlyDirectory()
    {
        if (IsLink)
        {
            throw new GitHubAppException($"The directory '{Directory}' is refused: it is a symbolic link. Name the directory that it leads to.") { Failure = GitHubAppFailure.InvalidInput };
        }

        if (!System.IO.Directory.Exists(Directory))
        {
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            if (!IsClosed(Directory, WindowsOwnerOnly.IsClosedDirectory))
            {
                throw new GitHubAppException($"The directory '{Directory}' is refused: it {WindowsOwnerOnly.Refusal}.") { Failure = GitHubAppFailure.InvalidInput };
            }

            return;
        }

        var mode = File.GetUnixFileMode(Directory);
        if (OwnerOnlyDirectory.LetsOthersIn(mode))
        {
            throw new GitHubAppException($"The directory '{Directory}' is refused: it has mode {Octal(mode)}, which lets group or others in; expected mode 0700.") { Failure = GitHubAppFailure.InvalidInput };
        }
    }

    /// <summary>Returns whether a directory is closed to other accounts, and refuses one whose access control list cannot be read.</summary>
    /// <param name="directory">The existing directory.</param>
    /// <param name="isClosed">Reads and judges the list.</param>
    /// <returns><see langword="true"/> when no other account can use the directory.</returns>
    /// <exception cref="GitHubAppException">The list cannot be read.</exception>
    internal static bool IsClosed(string directory, Func<string, bool> isClosed)
    {
        try
        {
            return isClosed(directory);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            throw new GitHubAppException($"The directory '{directory}' is refused: its access control list cannot be read.", exception) { Failure = GitHubAppFailure.InvalidInput };
        }
    }

    private static void CreateOwnerOnlyDirectory(string path)
    {
        if (System.IO.Directory.Exists(path))
        {
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            WindowsOwnerOnly.CreateDirectory(path);
            return;
        }

        if (Path.GetDirectoryName(path) is { } parent)
        {
            CreateOwnerOnlyDirectory(parent);
        }

        System.IO.Directory.CreateDirectory(path, DirectoryMode);
    }

    private static string SettingsJson(AppCredentials credentials) =>
        string.Create(CultureInfo.InvariantCulture, $$"""{"appId": {{credentials.AppId}}, "installationId": {{credentials.InstallationId}}}""") + "\n";

    private AppCredentials ReadSettings()
    {
        if (!File.Exists(SettingsPath))
        {
            throw new GitHubAppException($"The settings file '{SettingsPath}' does not exist.") { Failure = GitHubAppFailure.Credentials };
        }

        var text = GitHubAppKey.Read(SettingsPath, "settings file");
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            var credentials = new AppCredentials(root.GetProperty("appId").GetInt64(), root.GetProperty("installationId").GetInt64());
            return credentials.AppId > 0 && credentials.InstallationId > 0 ? credentials : throw new FormatException();
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new GitHubAppException($"The settings file '{SettingsPath}' must be a JSON object with positive integers appId and installationId.") { Failure = GitHubAppFailure.Credentials };
        }
    }
}
