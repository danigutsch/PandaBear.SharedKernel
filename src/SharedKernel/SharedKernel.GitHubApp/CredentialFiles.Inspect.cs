using System.Globalization;

namespace SharedKernel.GitHubApp;

public sealed partial class CredentialFiles
{
    private const UnixFileMode OwnerFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>
    /// Checks that the directory and both files exist, that no mode is wider than 0700 for the directory or 0600 for a file,
    /// and that the key and the settings parse. Reports each check and never repeats key material. Modes are not checked on Windows.
    /// </summary>
    /// <returns>One finding for each check; a problem makes the credentials unusable or unsafe.</returns>
    public IReadOnlyList<CredentialFinding> Inspect()
    {
        var findings = new List<CredentialFinding>();
        findings.Add(Mode("directory", Directory, DirectoryMode, System.IO.Directory.Exists(Directory)));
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
            return new CredentialFinding(false, $"{what}: exists, mode not checked on Windows");
        }

        var mode = File.GetUnixFileMode(path);
        var text = Convert.ToString((int)mode, 8).PadLeft(4, '0');
        return (mode & ~allowed) == 0
            ? new CredentialFinding(false, $"{what}: mode {text}")
            : new CredentialFinding(true, $"{what}: mode {text} is wider than {Convert.ToString((int)allowed, 8).PadLeft(4, '0')}");
    }
}
