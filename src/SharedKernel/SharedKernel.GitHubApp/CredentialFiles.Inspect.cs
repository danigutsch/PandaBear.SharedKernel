using System.Globalization;

namespace SharedKernel.GitHubApp;

public sealed partial class CredentialFiles
{
    private const UnixFileMode OwnerFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    // WHY: With a trailing separator the file system follows the link, and the directory would pass for a real one.
    private bool IsLink => new FileInfo(Path.TrimEndingDirectorySeparator(Directory)).LinkTarget is not null;

    /// <summary>
    /// Checks that the directory and both files exist, that the directory is no symbolic link, that no mode is wider
    /// than 0700 for the directory or 0600 for a file, and that the key and the settings parse. Reports each check and never
    /// repeats key material. On Windows, the access control lists stand in for the modes.
    /// </summary>
    /// <returns>One finding for each check; a problem makes the credentials unusable or unsafe.</returns>
    public IReadOnlyList<CredentialFinding> Inspect()
    {
        var findings = new List<CredentialFinding>();
        findings.Add(IsLink
            ? new CredentialFinding(true, $"directory: '{Directory}' is a symbolic link; name the directory that it leads to")
            : Mode("directory", Directory, DirectoryMode, System.IO.Directory.Exists(Directory)));
        findings.Add(Mode("key file", KeyPath, OwnerFile, File.Exists(KeyPath)));
        findings.Add(Mode("settings file", SettingsPath, OwnerFile, File.Exists(SettingsPath)));
        findings.Add(Check("private key", () =>
        {
            using var key = GitHubAppKey.Parse(GitHubAppKey.ReadFile(KeyPath));
            return string.Create(CultureInfo.InvariantCulture, $"RSA, {key.KeySize} bits");
        }));
        findings.Add(Check("settings", () =>
        {
            var credentials = ReadSettings();
            return string.Create(CultureInfo.InvariantCulture, $"App {credentials.AppId}, installation {credentials.InstallationId}");
        }));
        return findings;
    }

    private static CredentialFinding Check(string what, Func<string> read)
    {
        try
        {
            return new CredentialFinding(false, $"{what}: valid ({read()})");
        }
        catch (GitHubAppException exception)
        {
            return new CredentialFinding(true, $"{what}: {exception.Message}");
        }
    }

    private static CredentialFinding Mode(string what, string path, UnixFileMode allowed, bool exists)
    {
        if (!exists)
        {
            return new CredentialFinding(true, $"{what}: '{path}' does not exist");
        }

        if (OperatingSystem.IsWindows())
        {
            var isClosed = allowed == DirectoryMode ? WindowsOwnerOnly.IsClosedDirectory(path) : WindowsOwnerOnly.IsClosedFile(path);
            return isClosed
                ? new CredentialFinding(false, $"{what}: closed to other accounts")
                : new CredentialFinding(true, $"{what}: {WindowsOwnerOnly.Refusal}");
        }

        var mode = File.GetUnixFileMode(path);
        var text = Octal(mode);
        var isWide = allowed == DirectoryMode ? OwnerOnlyDirectory.LetsOthersIn(mode) : (mode & ~allowed) != 0;
        return isWide
            ? new CredentialFinding(true, $"{what}: mode {text} is wider than {Octal(allowed)}")
            : new CredentialFinding(false, $"{what}: mode {text}");
    }

    private static string Octal(UnixFileMode mode) => Convert.ToString((int)mode, 8).PadLeft(4, '0');
}
