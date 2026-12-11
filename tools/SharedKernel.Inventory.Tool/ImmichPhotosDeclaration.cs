using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>How a site checks that exported photographs reached Immich and how it imports a folder of them.</summary>
/// <param name="ApiKeyRef">The name of the environment variable that holds the photo owner's API key, or <see langword="null"/> when no window check is declared.</param>
/// <param name="DeviceId">The device identifier that uploads are recorded under.</param>
/// <param name="IgnoreDirectories">Names of directories, such as a NAS thumbnail directory, that an import never enters.</param>
/// <param name="MaxFileBytes">The largest file that an import accepts; a larger one refuses the whole run before anything is uploaded.</param>
/// <param name="MinUploadMiBPerSecond">The slowest sustained upload rate, in MiB per second, that the site accepts; it sets how long one file may take.</param>
/// <param name="Window">The member names of the export reports.</param>
internal sealed record ImmichPhotosDeclaration(string? ApiKeyRef, string DeviceId, IReadOnlyList<string> IgnoreDirectories, long MaxFileBytes, int MinUploadMiBPerSecond, ImmichWindowFormat Window)
{
    private const int MaxFileMebibytes = 1_048_576;

    /// <summary>Gets the email of the account that owns the API key, which the key must report and which must not be an administrator, or <see langword="null"/> when no key is declared.</summary>
    internal string? Email { get; init; }

    /// <summary>Reads the <c>photos</c> section.</summary>
    /// <exception cref="FormatException">The section contains an unknown or unsupported value.</exception>
    internal static ImmichPhotosDeclaration Read(YamlValue node)
    {
        var fields = Fields(node, [], ["apiKeyRef", "email", "deviceId", "ignoreDirectories", "maxFileMiB", "minUploadMiBPerSecond", "window"]);
        var device = fields.TryGetValue("deviceId", out var id) ? Text(id) : "sharedkernel-inventory";
        var ignore = fields.TryGetValue("ignoreDirectories", out var list) ? Items(list).Select(Directory).ToArray() : [];
        var mebibytes = fields.TryGetValue("maxFileMiB", out var size) ? Count(size, MaxFileMebibytes) : 4096;
        var rate = fields.TryGetValue("minUploadMiBPerSecond", out var speed) ? Count(speed, 1024) : 1;
        if (device.Length > 100 || device != device.Trim() || ignore.Distinct(StringComparer.Ordinal).Count() != ignore.Length || mebibytes == 0 || rate == 0)
        {
            throw new FormatException("photos declares an invalid device, a repeated directory or a zero size limit or upload rate.");
        }

        var email = fields.TryGetValue("email", out var account) ? Text(account) : null;
        if (fields.ContainsKey("apiKeyRef") != (email is not null) || (email is not null && (email != email.Trim() || !email.Contains('@', StringComparison.Ordinal) || email.Length > 254)))
        {
            throw new FormatException("photos.apiKeyRef and photos.email are declared together: the email names the non-administrator account that owns the key.");
        }

        return new(fields.TryGetValue("apiKeyRef", out var reference) ? ImmichSite.Reference(reference) : null, device, ignore, mebibytes * 1_048_576L, rate,
            fields.TryGetValue("window", out var window) ? ImmichWindowFormat.Read(window) : ImmichWindowFormat.Default)
        {
            Email = email
        };
    }

    private static string Directory(YamlValue value)
        => Text(value) is { Length: <= 128 } name && name == name.Trim() && !name.Contains('/', StringComparison.Ordinal) && !name.Contains('\\', StringComparison.Ordinal) && name is not ("." or "..")
            ? name : throw new FormatException("An ignored directory is a single directory name.");
}
