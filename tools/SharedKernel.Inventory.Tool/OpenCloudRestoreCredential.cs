using SharedKernel.ConfigurationFiles.Yaml;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the credential that a restore check logs in with, without ever showing it.</summary>
internal static class OpenCloudRestoreCredential
{
    private const int MaxConfiguration = 1_048_576;
    private const int MaxTokenFile = 4096;
    private const UnixFileMode Others = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

    /// <summary>Reads <c>idm.service_user_passwords.admin_password</c> out of the restored configuration.</summary>
    /// <returns>The password, or <see langword="null"/> when the file is not readable YAML or carries no such value.</returns>
    internal static async Task<string?> AdminPassword(string configFile, CancellationToken ct)
    {
        try
        {
            var bytes = await BoundedReader.ReadFile(configFile, MaxConfiguration, ct).ConfigureAwait(false);
            var text = bytes is null ? null : new System.Text.UTF8Encoding(false, true).GetString(bytes);
            var node = text is null ? null : Child(Child(Child(YamlDocument.Read(text), "idm"), "service_user_passwords"), "admin_password");
            return node is { Kind: YamlValueKind.Scalar, Text.Length: > 0 } ? node.Text : null;
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException or System.Text.DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>Reads a transient local app token, refusing a link, a directory, a file that other users can touch, an oversized file or an empty one.</summary>
    /// <returns>The token, or <see langword="null"/> when the file is missing or unsafe.</returns>
    internal static async Task<string?> PrivateToken(string path, CancellationToken ct)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.LinkTarget is not null || info.Attributes.HasFlag(FileAttributes.Directory) || info.Length > MaxTokenFile
                || (!OperatingSystem.IsWindows() && (info.UnixFileMode & Others) != 0))
            {
                return null;
            }

            var token = (await File.ReadAllTextAsync(path, ct).ConfigureAwait(false)).Trim();
            return token.Length == 0 ? null : token;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static YamlValue? Child(YamlValue? node, string name)
        => node is { Kind: YamlValueKind.Mapping } ? node.Entries.Where(entry => entry.Key.Kind == YamlValueKind.Scalar && entry.Key.Text == name).Select(static entry => entry.Value).FirstOrDefault() : null;
}
